// VillageOS managed-microservice example — Go (standard library only).
//
// A managed microservice is a handler that Mycelium (the VillageOS gateway)
// launches as a daemon and calls when a relationship with the service's
// predicate is created. The full contract is HTTP + a single JWT signed on the
// P-256 elliptic curve (ES256). The key a handler holds checks a signature and
// cannot produce one.
//
// Lifecycle:
//  1. Mycelium launches:  ./app --port=5101 --myceliumUrl=https://localhost:7243 \
//     --issuer=VillageOS --audience=<this service's own name>
//     with Token and VerificationKey set on the daemon's environment. A service
//     started by hand is given ApiKey there in place of Token, and VerificationKey
//     as well: without it the service refuses to start.
//  2. On startup the service registers (POST /api/mycelium/register).
//  3. Mycelium calls POST /handle for each matching relationship (JWT-authed).
//  4. On shutdown (SIGINT/SIGTERM or POST /shutdown) it stops answering; the
//     broker's liveness monitor removes the registration.
package main

import (
	"context"
	"crypto/ecdsa"
	"crypto/rand"
	"crypto/sha256"
	"crypto/x509"
	"encoding/base64"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"log"
	"math/big"
	"net/http"
	"net/url"
	"os"
	"os/signal"
	"strconv"
	"strings"
	"sync"
	"sync/atomic"
	"syscall"
	"time"
)

const serviceName = "Go"

type config struct {
	Port            int
	MyceliumURL     string
	APIKey          string // exchanged with Mycelium for a short-lived JWT, and exchanged again before that runs out
	Token           string // pre-minted service JWT, given in place of a key
	VerificationKey string // base64 of Mycelium's public signing key, for checking inbound JWTs
	Issuer          string
	Audience        string // this service's own name; a token addressed elsewhere is refused
}

// A credential is read from the environment alone. A command line is visible to every process on
// the host and is recorded by anything that logs the line a service was started with.
func parseArgs(args []string, environment func(string) string) (config, error) {
	c := config{
		APIKey:          environment("ApiKey"),
		Token:           environment("Token"),
		VerificationKey: environment("VerificationKey"),
	}
	var portSet, urlSet bool
	for _, a := range args {
		k, v, ok := strings.Cut(a, "=")
		if !ok {
			continue
		}
		switch k {
		case "--port":
			p, err := strconv.Atoi(v)
			if err != nil || p < 1 || p > 65535 {
				return c, fmt.Errorf("invalid --port %q", v)
			}
			c.Port, portSet = p, true
		case "--myceliumUrl":
			c.MyceliumURL, urlSet = strings.TrimRight(v, "/"), true
		case "--issuer":
			if v != "" {
				c.Issuer = v
			}
		case "--audience":
			if v != "" {
				c.Audience = v
			}
		}
	}
	if !portSet || !urlSet {
		return c, errors.New("missing required --port and/or --myceliumUrl")
	}
	// A token and a key act as different callers with different reach, so a service runs on one.
	if c.APIKey != "" && c.Token != "" {
		return c, errors.New("give ApiKey or Token, not both")
	}
	// No default issuer or recipient name to fall back on. Each handler is addressed by its own
	// name, so a shared default could not be correct for anyone and would refuse every call.
	if c.VerificationKey != "" && (c.Issuer == "" || c.Audience == "") {
		return c, errors.New("a VerificationKey needs --issuer and --audience; Mycelium passes both")
	}
	return c, nil
}

const usage = `Usage: app --port=<port> --myceliumUrl=<url> [--issuer=<iss>] [--audience=<aud>]
  --port        Port to listen on (1-65535)
  --myceliumUrl Base URL of the VillageOS Mycelium gateway
  --issuer      JWT issuer Mycelium signs with; required with a VerificationKey
  --audience    This service's own name, which an inbound token must carry; required with a VerificationKey

Credentials come from the environment, never the command line:
  ApiKey           API key, exchanged with Mycelium for a short-lived JWT and exchanged again before that runs out
  Token            Service JWT for authenticating to Mycelium; give ApiKey or Token, not both
  VerificationKey  Base64 of Mycelium's public signing key, for checking inbound /handle requests; the service refuses to start without it

With neither ApiKey nor Token the service answers its own routes and makes no call to Mycelium.`

// How long before a held token runs out it is replaced, so a call in flight never carries one that
// expires on the way.
const replacementLead = 30 * time.Second

const keyPrefixLength = 17

var errNoCredential = errors.New("neither ApiKey nor Token is set")

type service struct {
	cfg       config
	handlerID string
	requests  atomic.Int64
	client    *http.Client
	now       func() time.Time
	wait      func(time.Duration)

	holding         sync.Mutex
	heldToken       string
	heldTokenExpiry time.Time
}

func (s *service) clock() time.Time {
	if s.now == nil {
		return time.Now()
	}
	return s.now()
}

// A key is presented before a token given beside it: a token runs out and the key can replace it.
func (s *service) token() (string, error) {
	if s.cfg.APIKey != "" {
		return s.tokenFromTheKey()
	}
	if s.cfg.Token != "" {
		return s.cfg.Token, nil
	}
	return "", errNoCredential
}

func (s *service) tokenFromTheKey() (string, error) {
	s.holding.Lock()
	defer s.holding.Unlock()
	if s.heldToken != "" && s.clock().Before(s.heldTokenExpiry.Add(-replacementLead)) {
		return s.heldToken, nil
	}

	form := url.Values{"grant_type": {"client_credentials"}}
	req, _ := http.NewRequest(http.MethodPost, s.cfg.MyceliumURL+"/oauth/token", strings.NewReader(form.Encode()))
	req.Header.Set("Content-Type", "application/x-www-form-urlencoded")
	req.SetBasicAuth(s.cfg.APIKey[:min(keyPrefixLength, len(s.cfg.APIKey))], s.cfg.APIKey)
	resp, err := s.client.Do(req)
	if err != nil {
		return "", err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusOK {
		return "", notTakenBy(resp, fmt.Sprintf("mycelium refused to exchange the API key (%d)", resp.StatusCode))
	}
	var body struct {
		AccessToken string `json:"access_token"`
		ExpiresIn   int64  `json:"expires_in"`
	}
	if err := json.NewDecoder(resp.Body).Decode(&body); err != nil {
		return "", err
	}
	if body.AccessToken == "" {
		return "", errors.New("mycelium answered the API key with no token")
	}
	if body.ExpiresIn <= 0 {
		return "", errors.New("mycelium answered the API key with a token that states no lifetime, so it cannot be held")
	}
	s.heldToken, s.heldTokenExpiry = body.AccessToken, s.clock().Add(time.Duration(body.ExpiresIn)*time.Second)
	return body.AccessToken, nil
}

const firstPause = time.Second

// Capped, so a broker that names an hour is asked again within minutes of being ready.
const longestPause = 5 * time.Minute

type notTaken struct {
	message    string
	status     int
	retryAfter *time.Duration
}

func (n *notTaken) Error() string { return n.message }

func notTakenBy(resp *http.Response, message string) *notTaken {
	answer := &notTaken{message: message, status: resp.StatusCode}
	if seconds, err := strconv.Atoi(resp.Header.Get("Retry-After")); err == nil && seconds >= 0 {
		named := time.Duration(min(seconds, int(longestPause/time.Second))) * time.Second
		answer.retryAfter = &named
	}
	return answer
}

// 408 and 429 say the same call may be taken later and a refused connection is a broker not yet
// listening; every other 4xx, a certificate or a name fails the same way when asked again.
func asksAgain(err error) bool {
	var answer *notTaken
	if errors.As(err, &answer) {
		return answer.status < 400 || answer.status >= 500 ||
			answer.status == http.StatusRequestTimeout || answer.status == http.StatusTooManyRequests
	}
	return errors.Is(err, syscall.ECONNREFUSED)
}

func pauseAfter(failuresInARow int, retryAfter *time.Duration) time.Duration {
	if retryAfter != nil {
		return min(*retryAfter, longestPause)
	}
	return min(longestPause, firstPause<<min(failuresInARow-1, 30))
}

func (s *service) pause(length time.Duration) {
	if s.wait == nil {
		time.Sleep(length)
		return
	}
	s.wait(length)
}

// registration registers with Mycelium and says what happened. A call carrying no credential is
// always refused, so with none the service makes no call.
func (s *service) registration() string {
	for asks := 1; ; asks++ {
		err := s.register()
		switch {
		case err == nil:
			return "registered with mycelium as " + s.handlerID
		case errors.Is(err, errNoCredential):
			return "neither ApiKey nor Token is set, so this service has not registered with mycelium"
		case !asksAgain(err):
			return fmt.Sprintf("registration failed: %v", err)
		}
		if asks == 1 {
			log.Printf("mycelium has not taken the registration (%v); it is asked again, each pause longer, until it does", err)
		}
		var answer *notTaken
		var retryAfter *time.Duration
		if errors.As(err, &answer) {
			retryAfter = answer.retryAfter
		}
		s.pause(pauseAfter(asks, retryAfter))
	}
}

func (s *service) register() error {
	tok, err := s.token()
	if err != nil {
		return fmt.Errorf("get token: %w", err)
	}
	base := fmt.Sprintf("http://localhost:%d", s.cfg.Port)
	payload, _ := json.Marshal(map[string]string{
		"handlerId":      s.handlerID,
		"serviceName":    serviceName,
		"endpointUrl":    base,
		"startCommand":   "endpoint-service",
		"stopEndpoint":   base + "/shutdown",
		"healthEndpoint": base + "/health",
	})
	req, _ := http.NewRequest(http.MethodPost, s.cfg.MyceliumURL+"/api/mycelium/register", strings.NewReader(string(payload)))
	req.Header.Set("Content-Type", "application/json")
	req.Header.Set("Authorization", "Bearer "+tok)
	resp, err := s.client.Do(req)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	if resp.StatusCode < 200 || resp.StatusCode >= 300 {
		return notTakenBy(resp, fmt.Sprintf("register returned %d", resp.StatusCode))
	}
	return nil
}

// Write kinds — Facts, Observations, Sediment. docs/SERVICE_CONTRACT.md § "Writing data back".

type observationSample struct {
	Property   string `json:"property"`
	Value      any    `json:"value"`
	ObservedAt string `json:"observedAt,omitempty"` // ISO-8601; omit to let Mycelium stamp now
}

type sedimentReading struct {
	ObjectID   string `json:"objectId"`
	Property   string `json:"property"`
	Value      any    `json:"value"`
	ObservedAt string `json:"observedAt"` // required — sediment is historical
}

type sedimentResult struct {
	BatchID string `json:"batchId"`
	Series  int    `json:"series"`
	Buckets int    `json:"buckets"`
	Samples int64  `json:"samples"`
}

// post issues an authenticated JSON POST to a Mycelium path.
func (s *service) post(path string, body any) (*http.Response, error) {
	tok, err := s.token()
	if err != nil {
		return nil, fmt.Errorf("get token: %w", err)
	}
	payload, err := json.Marshal(body)
	if err != nil {
		return nil, err
	}
	req, _ := http.NewRequest(http.MethodPost, s.cfg.MyceliumURL+path, strings.NewReader(string(payload)))
	req.Header.Set("Content-Type", "application/json")
	req.Header.Set("Authorization", "Bearer "+tok)
	return s.client.Do(req)
}

// setFact asserts a structural Fact and returns the commit sequence number (405 if ObservationOnly).
func (s *service) setFact(thingID, property string, value any) (int64, error) {
	resp, err := s.post(fmt.Sprintf("/api/things/%s/properties/%s/facts", thingID, url.PathEscape(property)),
		map[string]any{"value": value})
	if err != nil {
		return 0, err
	}
	defer resp.Body.Close()
	if resp.StatusCode != http.StatusCreated {
		return 0, fmt.Errorf("fact write returned %d", resp.StatusCode)
	}
	var out struct {
		SequenceNumber int64 `json:"sequenceNumber"`
	}
	_ = json.NewDecoder(resp.Body).Decode(&out)
	return out.SequenceNumber, nil
}

// recordObservation records one Observation (202); pass observedAt for late samples, "" for now (405 if FactOnly).
func (s *service) recordObservation(thingID, property string, value any, observedAt string) error {
	body := map[string]any{"value": value}
	if observedAt != "" {
		body["observedAt"] = observedAt
	}
	resp, err := s.post(fmt.Sprintf("/api/things/%s/properties/%s/observations", thingID, url.PathEscape(property)), body)
	if err != nil {
		return err
	}
	defer resp.Body.Close()
	if resp.StatusCode < 200 || resp.StatusCode >= 300 {
		return fmt.Errorf("observation write returned %d", resp.StatusCode)
	}
	return nil
}

// recordObservations records many samples in one batch (202) and returns the accepted count.
func (s *service) recordObservations(thingID string, samples []observationSample) (int, error) {
	if len(samples) == 0 {
		return 0, nil
	}
	resp, err := s.post(fmt.Sprintf("/api/things/%s/observations", thingID), samples)
	if err != nil {
		return 0, err
	}
	defer resp.Body.Close()
	if resp.StatusCode < 200 || resp.StatusCode >= 300 {
		return 0, fmt.Errorf("observation batch returned %d", resp.StatusCode)
	}
	var out struct {
		Accepted int `json:"accepted"`
	}
	_ = json.NewDecoder(resp.Body).Decode(&out)
	return out.Accepted, nil
}

// depositSediment bulk-loads historical readings to sealed Sapwood (202); entities must already exist.
func (s *service) depositSediment(readings []sedimentReading) (sedimentResult, error) {
	var res sedimentResult
	if len(readings) == 0 {
		return res, errors.New("at least one reading is required")
	}
	resp, err := s.post("/api/sediment", readings)
	if err != nil {
		return res, err
	}
	defer resp.Body.Close()
	if resp.StatusCode < 200 || resp.StatusCode >= 300 {
		return res, fmt.Errorf("sediment deposit returned %d", resp.StatusCode)
	}
	_ = json.NewDecoder(resp.Body).Decode(&res)
	return res, nil
}

// demoWriteKinds drives one of each write kind against an existing Thing. POST {"thingId":"..."}.
func (s *service) demoWriteKinds(w http.ResponseWriter, r *http.Request) {
	var req struct {
		ThingID string `json:"thingId"`
	}
	raw, _ := io.ReadAll(r.Body)
	_ = json.Unmarshal(raw, &req)
	if req.ThingID == "" {
		writeJSON(w, http.StatusBadRequest, map[string]any{"error": "thingId is required"})
		return
	}
	now := time.Now().UTC()
	fail := func(step string, err error) {
		writeJSON(w, http.StatusInternalServerError, map[string]any{"step": step, "error": err.Error()})
	}

	seq, err := s.setFact(req.ThingID, "status", "active")
	if err != nil {
		fail("fact", err)
		return
	}
	if err := s.recordObservation(req.ThingID, "temperature", 21.5, now.Format(time.RFC3339)); err != nil {
		fail("observation", err)
		return
	}
	accepted, err := s.recordObservations(req.ThingID, []observationSample{
		{Property: "temperature", Value: 21.7}, {Property: "flow", Value: 3.1},
	})
	if err != nil {
		fail("observation-batch", err)
		return
	}
	deposit, err := s.depositSediment([]sedimentReading{
		{ObjectID: req.ThingID, Property: "temperature", Value: 19.8, ObservedAt: now.AddDate(0, 0, -1).Format(time.RFC3339)},
		{ObjectID: req.ThingID, Property: "temperature", Value: 20.4, ObservedAt: now.AddDate(0, 0, -1).Add(time.Hour).Format(time.RFC3339)},
	})
	if err != nil {
		fail("sediment", err)
		return
	}
	writeJSON(w, http.StatusOK, map[string]any{
		"factSequence":         seq,
		"observationsAccepted": accepted + 1,
		"sedimentBatchId":      deposit.BatchID,
		"sedimentSamples":      deposit.Samples,
	})
}

// Snapshot selector — subscribe to a slice of the model.
// docs/SERVICE_CONTRACT.md § "Selecting a slice".

type traverseRule struct {
	Predicate string `json:"predicate"`
	Direction string `json:"direction,omitempty"`
	Depth     int    `json:"depth,omitempty"`
}

type selector struct {
	All      bool           `json:"all,omitempty"`
	Ids      []string       `json:"ids,omitempty"`
	Names    []string       `json:"names,omitempty"`
	Types    []string       `json:"types,omitempty"`
	Traverse []traverseRule `json:"traverse,omitempty"`
}

type snapshotThing struct {
	ID   string `json:"id"`
	Name string `json:"name"`
}

type subscribeResult struct {
	SubscriptionID string `json:"subscriptionId"`
	Watermark      int64  `json:"watermark"`
	Snapshot       struct {
		Things        []snapshotThing `json:"things"`
		Relationships []struct {
			ID string `json:"id"`
		} `json:"relationships"`
	} `json:"snapshot"`
}

// sliceByTypeAndTraverse selects every Thing of typ plus its depth-1 neighbours along predicate.
func sliceByTypeAndTraverse(typ, predicate string) selector {
	return selector{Types: []string{typ}, Traverse: []traverseRule{{Predicate: predicate, Direction: "outgoing", Depth: 1}}}
}

// subscribe POSTs the selector to /api/subscriptions and returns the resolved snapshot closure.
func (s *service) subscribe(sel selector) (subscribeResult, error) {
	var res subscribeResult
	resp, err := s.post("/api/subscriptions", sel)
	if err != nil {
		return res, err
	}
	defer resp.Body.Close()
	if resp.StatusCode < 200 || resp.StatusCode >= 300 {
		body, _ := io.ReadAll(resp.Body)
		return res, &refusal{Status: resp.StatusCode, Body: body}
	}
	return res, json.NewDecoder(resp.Body).Decode(&res)
}

// refusal carries the platform's own status and words, so a demo can pass a refused slice on as given.
type refusal struct {
	Status int
	Body   []byte
}

func (r *refusal) Error() string {
	return fmt.Sprintf("the platform refused the subscription with %d: %s", r.Status, r.Body)
}

// Declared by the shared site templates, so the demo slices on any seeded model.
const (
	defaultSliceType      = "OpenDataSource"
	defaultSlicePredicate = "provides"
)

// unsubscribe releases a subscription (best-effort).
func (s *service) unsubscribe(id string) {
	tok, err := s.token()
	if err != nil {
		return
	}
	req, _ := http.NewRequest(http.MethodDelete, s.cfg.MyceliumURL+"/api/subscriptions/"+id, nil)
	req.Header.Set("Authorization", "Bearer "+tok)
	if resp, err := s.client.Do(req); err == nil {
		resp.Body.Close()
	}
}

// demoSubscribe subscribes for a slice and reports its closure. POST {"type":"...","predicate":"..."}.
func (s *service) demoSubscribe(w http.ResponseWriter, r *http.Request) {
	var req struct {
		Type      string `json:"type"`
		Predicate string `json:"predicate"`
	}
	raw, _ := io.ReadAll(r.Body)
	_ = json.Unmarshal(raw, &req)
	if req.Type == "" {
		req.Type = defaultSliceType
	}
	if req.Predicate == "" {
		req.Predicate = defaultSlicePredicate
	}
	sub, err := s.subscribe(sliceByTypeAndTraverse(req.Type, req.Predicate))
	var refused *refusal
	if errors.As(err, &refused) {
		w.Header().Set("Content-Type", "application/json")
		w.WriteHeader(refused.Status)
		_, _ = w.Write(refused.Body)
		return
	}
	if err != nil {
		writeJSON(w, http.StatusInternalServerError, map[string]any{"error": err.Error()})
		return
	}
	names := make([]string, 0, len(sub.Snapshot.Things))
	for _, t := range sub.Snapshot.Things {
		if t.Name != "" {
			names = append(names, t.Name)
		} else {
			names = append(names, t.ID)
		}
	}
	s.unsubscribe(sub.SubscriptionID)
	writeJSON(w, http.StatusOK, map[string]any{
		"subscriptionId": sub.SubscriptionID,
		"watermark":      sub.Watermark,
		"things":         len(sub.Snapshot.Things),
		"relationships":  len(sub.Snapshot.Relationships),
		"thingNames":     names,
	})
}

// relationship mirrors the payload Mycelium POSTs to /handle.
type relationship struct {
	RelationshipID string         `json:"relationshipId"`
	SubjectID      string         `json:"subjectId"`
	TargetID       string         `json:"targetId"`
	SubjectName    string         `json:"subjectName"`
	TargetName     string         `json:"targetName"`
	ModelID        string         `json:"modelId"`
	Properties     map[string]any `json:"properties"`
}

func writeJSON(w http.ResponseWriter, status int, v any) {
	w.Header().Set("Content-Type", "application/json")
	w.WriteHeader(status)
	_ = json.NewEncoder(w).Encode(v)
}

func (s *service) handleRelationship(w http.ResponseWriter, r *http.Request) {
	n := s.requests.Add(1)
	raw, err := io.ReadAll(r.Body)
	if err != nil {
		writeJSON(w, http.StatusBadRequest, map[string]any{"success": false, "error": "unreadable body"})
		return
	}
	var rel relationship
	_ = json.Unmarshal(raw, &rel)
	log.Printf("handle #%d: relationship %s (%s -> %s)", n, rel.RelationshipID, rel.SubjectName, rel.TargetName)

	var echo any
	_ = json.Unmarshal(raw, &echo)
	writeJSON(w, http.StatusOK, map[string]any{
		"success":        true,
		"service":        serviceName,
		"requestNumber":  n,
		"relationshipId": rel.RelationshipID,
		"status":         "handled",
		"echo":           echo,
	})
}

func (s *service) health(w http.ResponseWriter, _ *http.Request) {
	writeJSON(w, http.StatusOK, map[string]any{
		"status":            "Healthy",
		"service":           serviceName,
		"requestsProcessed": s.requests.Load(),
		"processId":         os.Getpid(),
	})
}

func (s *service) stats(w http.ResponseWriter, _ *http.Request) {
	writeJSON(w, http.StatusOK, map[string]any{
		"service":           serviceName,
		"version":           "1.0.0",
		"requestsProcessed": s.requests.Load(),
		"handlerId":         s.handlerID,
		"myceliumUrl":       s.cfg.MyceliumURL,
	})
}

const stopTokenType = "service_stop"

// requireAuth requires a valid Bearer JWT, and refuses a stop token.
func (s *service) requireAuth(next http.HandlerFunc) http.HandlerFunc {
	return s.requireToken(false, next)
}

// requireStopToken guards the stop route, which takes only a stop token.
func (s *service) requireStopToken(next http.HandlerFunc) http.HandlerFunc {
	return s.requireToken(true, next)
}

func (s *service) requireToken(forTheStopRoute bool, next http.HandlerFunc) http.HandlerFunc {
	key, err := publicKey(s.cfg.VerificationKey)
	if err != nil {
		log.Fatalf("invalid VerificationKey: %v", err)
	}
	return func(w http.ResponseWriter, r *http.Request) {
		auth := r.Header.Get("Authorization")
		tok, ok := strings.CutPrefix(auth, "Bearer ")
		if !ok {
			writeJSON(w, http.StatusUnauthorized, map[string]any{"error": "missing bearer token"})
			return
		}
		if err := verifyES256(tok, key, s.cfg.Issuer, s.cfg.Audience); err != nil {
			writeJSON(w, http.StatusUnauthorized, map[string]any{"error": err.Error()})
			return
		}
		if (tokenTypeOf(tok) == stopTokenType) != forTheStopRoute {
			writeJSON(w, http.StatusForbidden, map[string]any{"error": "this route does not take this kind of token"})
			return
		}
		next(w, r)
	}
}

// tokenTypeOf reads the token type of a token verifyES256 has already accepted.
func tokenTypeOf(token string) string {
	payloadJSON, err := base64.RawURLEncoding.DecodeString(strings.Split(token, ".")[1])
	if err != nil {
		return ""
	}
	var claims struct {
		TokenType string `json:"vos:token_type"`
	}
	_ = json.Unmarshal(payloadJSON, &claims)
	return claims.TokenType
}

// publicKey reads the base64 SubjectPublicKeyInfo encoding Mycelium hands out.
func publicKey(base64Key string) (*ecdsa.PublicKey, error) {
	der, err := base64.StdEncoding.DecodeString(base64Key)
	if err != nil {
		return nil, errors.New("not base64")
	}
	parsed, err := x509.ParsePKIXPublicKey(der)
	if err != nil {
		return nil, err
	}
	key, ok := parsed.(*ecdsa.PublicKey)
	if !ok {
		return nil, errors.New("not an elliptic-curve public key")
	}
	return key, nil
}

// verifyES256 allows 30s of clock skew, matching ServiceTokenValidator on the .NET side.
//
// The algorithm is checked against the one name accepted rather than honoured from the token. A
// checker that trusted the token's own claim would accept a token signed with this public key used
// as a plain shared secret, which is a value every handler holds.
func verifyES256(token string, key *ecdsa.PublicKey, issuer, audience string) error {
	parts := strings.Split(token, ".")
	if len(parts) != 3 {
		return errors.New("malformed token")
	}
	headerJSON, err := base64.RawURLEncoding.DecodeString(parts[0])
	if err != nil {
		return errors.New("bad header encoding")
	}
	var header struct {
		Alg string `json:"alg"`
	}
	if err := json.Unmarshal(headerJSON, &header); err != nil {
		return errors.New("bad header json")
	}
	if header.Alg != "ES256" {
		return errors.New("unaccepted signature algorithm")
	}
	signature, err := base64.RawURLEncoding.DecodeString(parts[2])
	if err != nil {
		return errors.New("bad signature encoding")
	}
	if len(signature) != 64 {
		return errors.New("signature mismatch")
	}
	digest := sha256.Sum256([]byte(parts[0] + "." + parts[1]))
	r := new(big.Int).SetBytes(signature[:32])
	sig := new(big.Int).SetBytes(signature[32:])
	if !ecdsa.Verify(key, digest[:], r, sig) {
		return errors.New("signature mismatch")
	}
	payloadJSON, err := base64.RawURLEncoding.DecodeString(parts[1])
	if err != nil {
		return errors.New("bad payload encoding")
	}
	var claims struct {
		Iss string          `json:"iss"`
		Aud json.RawMessage `json:"aud"`
		Exp int64           `json:"exp"`
		Nbf int64           `json:"nbf"`
	}
	if err := json.Unmarshal(payloadJSON, &claims); err != nil {
		return errors.New("bad payload json")
	}
	const skew = 30
	now := time.Now().Unix()
	if claims.Exp != 0 && now > claims.Exp+skew {
		return errors.New("token expired")
	}
	if claims.Nbf != 0 && now < claims.Nbf-skew {
		return errors.New("token not yet valid")
	}
	if claims.Iss != issuer {
		return errors.New("issuer mismatch")
	}
	if !audienceMatches(claims.Aud, audience) {
		return errors.New("audience mismatch")
	}
	return nil
}

// audienceMatches handles aud being either a string or an array of strings.
func audienceMatches(raw json.RawMessage, want string) bool {
	if len(raw) == 0 {
		return false
	}
	var one string
	if json.Unmarshal(raw, &one) == nil {
		return one == want
	}
	var many []string
	if json.Unmarshal(raw, &many) == nil {
		for _, a := range many {
			if a == want {
				return true
			}
		}
	}
	return false
}

func newUUID() string {
	var b [16]byte
	_, _ = rand.Read(b[:])
	b[6] = (b[6] & 0x0f) | 0x40 // version 4
	b[8] = (b[8] & 0x3f) | 0x80 // variant 10
	return fmt.Sprintf("%x-%x-%x-%x-%x", b[0:4], b[4:6], b[6:8], b[8:10], b[10:16])
}

func refusalToStart(c config) error {
	if c.VerificationKey != "" {
		return nil
	}
	return fmt.Errorf("%s could not start: no VerificationKey is set. "+
		"Give the service Mycelium's public signing key so it can check each call's token", serviceName)
}

func main() {
	cfg, err := parseArgs(os.Args[1:], os.Getenv)
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		fmt.Fprintln(os.Stderr, usage)
		os.Exit(1)
	}
	if refusal := refusalToStart(cfg); refusal != nil {
		fmt.Fprintln(os.Stderr, refusal)
		os.Exit(1)
	}

	s := &service{cfg: cfg, handlerID: newUUID(), client: &http.Client{Timeout: 5 * time.Second}}
	log.Printf("VillageOS %s microservice — port %d, mycelium %s", serviceName, cfg.Port, cfg.MyceliumURL)

	srv := &http.Server{Addr: fmt.Sprintf("localhost:%d", cfg.Port)}
	srv.Handler = s.routes(srv)

	go func() {
		time.Sleep(200 * time.Millisecond)
		log.Print(s.registration())
	}()

	stop := make(chan os.Signal, 1)
	signal.Notify(stop, syscall.SIGINT, syscall.SIGTERM)
	go func() {
		<-stop
		s.shutdown(srv)
	}()

	if err := srv.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
		log.Fatalf("server error: %v", err)
	}
	log.Printf("stopped")
}

func (s *service) routes(srv *http.Server) *http.ServeMux {
	mux := http.NewServeMux()
	mux.HandleFunc("POST /handle", s.requireAuth(s.handleRelationship))
	mux.HandleFunc("POST /demo/write-kinds", s.requireAuth(s.demoWriteKinds))
	mux.HandleFunc("POST /demo/subscribe", s.requireAuth(s.demoSubscribe))
	mux.HandleFunc("GET /health", s.health)
	mux.HandleFunc("GET /stats", s.stats)
	mux.HandleFunc("POST /shutdown", s.requireStopToken(func(w http.ResponseWriter, _ *http.Request) {
		writeJSON(w, http.StatusOK, map[string]any{"message": "Shutting down " + serviceName + " microservice"})
		go func() {
			time.Sleep(300 * time.Millisecond)
			s.shutdown(srv)
		}()
	}))
	return mux
}

func (s *service) shutdown(srv *http.Server) {
	log.Printf("shutting down — processed %d request(s)", s.requests.Load())
	ctx, cancel := context.WithTimeout(context.Background(), 5*time.Second)
	defer cancel()
	_ = srv.Shutdown(ctx)
}
