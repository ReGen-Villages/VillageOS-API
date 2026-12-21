package main

import (
	"crypto/ecdsa"
	"crypto/elliptic"
	"crypto/hmac"
	"crypto/rand"
	"crypto/sha256"
	"crypto/x509"
	"encoding/base64"
	"encoding/json"
	"errors"
	"fmt"
	"io"
	"net"
	"net/http"
	"net/http/httptest"
	"os"
	"strconv"
	"strings"
	"sync/atomic"
	"syscall"
	"testing"
	"time"
)

const thisHandler = "go-echo-handler"

// myceliumKeyPair stands in for the pair Mycelium generates.
func myceliumKeyPair(t *testing.T) *ecdsa.PrivateKey {
	t.Helper()
	pair, err := ecdsa.GenerateKey(elliptic.P256(), rand.Reader)
	if err != nil {
		t.Fatalf("could not generate a key pair: %v", err)
	}
	return pair
}

// verificationKey encodes the public half the way Mycelium hands it to a daemon.
func verificationKey(t *testing.T, pair *ecdsa.PrivateKey) string {
	t.Helper()
	der, err := x509.MarshalPKIXPublicKey(&pair.PublicKey)
	if err != nil {
		t.Fatalf("could not encode the public half: %v", err)
	}
	return base64.StdEncoding.EncodeToString(der)
}

func encodeSegment(v any) string {
	b, _ := json.Marshal(v)
	return base64.RawURLEncoding.EncodeToString(b)
}

// makeToken signs claims the way Mycelium does.
func makeToken(t *testing.T, pair *ecdsa.PrivateKey, claims map[string]any) string {
	t.Helper()
	signing := encodeSegment(map[string]string{"alg": "ES256", "typ": "JWT"}) + "." + encodeSegment(claims)
	digest := sha256.Sum256([]byte(signing))
	r, s, err := ecdsa.Sign(rand.Reader, pair, digest[:])
	if err != nil {
		t.Fatalf("could not sign: %v", err)
	}
	signature := make([]byte, 64)
	r.FillBytes(signature[:32])
	s.FillBytes(signature[32:])
	return signing + "." + base64.RawURLEncoding.EncodeToString(signature)
}

// forgedFromTheVerificationKey is what someone who reads the key off a daemon can produce: a token
// signed with the public half used as a plain shared secret.
func forgedFromTheVerificationKey(t *testing.T, pair *ecdsa.PrivateKey, claims map[string]any) string {
	t.Helper()
	key, _ := base64.StdEncoding.DecodeString(verificationKey(t, pair))
	signing := encodeSegment(map[string]string{"alg": "HS256", "typ": "JWT"}) + "." + encodeSegment(claims)
	mac := hmac.New(sha256.New, key)
	mac.Write([]byte(signing))
	return signing + "." + base64.RawURLEncoding.EncodeToString(mac.Sum(nil))
}

func validClaims() map[string]any {
	now := time.Now().Unix()
	return map[string]any{
		"iss": "VillageOS", "aud": thisHandler, "sub": "mycelium",
		"vos:token_type": "mycelium_request",
		"iat":            now, "nbf": now, "exp": now + 60,
	}
}

func emptyEnvironment(string) string { return "" }

func TestParseArgs(t *testing.T) {
	cfg, err := parseArgs([]string{"--port=5101", "--myceliumUrl=https://localhost:7243/"}, emptyEnvironment)
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if cfg.Port != 5101 || cfg.MyceliumURL != "https://localhost:7243" {
		t.Fatalf("bad parse: %+v", cfg)
	}
	if cfg.Issuer != "" || cfg.Audience != "" {
		t.Fatalf("no issuer or recipient name may be defaulted: %+v", cfg)
	}
	if _, err := parseArgs([]string{"--port=5101"}, emptyEnvironment); err == nil {
		t.Fatal("expected error when --myceliumUrl missing")
	}
	if _, err := parseArgs([]string{"--port=0", "--myceliumUrl=x"}, emptyEnvironment); err == nil {
		t.Fatal("expected error for out-of-range port")
	}
}

func TestAServiceGivenNoVerificationKeyRefusesToStartAndNamesTheSetting(t *testing.T) {
	cfg, err := parseArgs([]string{"--port=5101", "--myceliumUrl=https://x"}, emptyEnvironment)
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	refusal := refusalToStart(cfg)
	if refusal == nil || !strings.Contains(refusal.Error(), "VerificationKey") {
		t.Fatalf("expected a refusal naming VerificationKey, got %v", refusal)
	}
}

func TestAServiceGivenItsVerificationKeyStarts(t *testing.T) {
	cfg := config{Port: 5101, MyceliumURL: "https://x", VerificationKey: "a-key", Issuer: "VillageOS", Audience: "go-echo-handler"}
	if refusal := refusalToStart(cfg); refusal != nil {
		t.Fatalf("expected no refusal, got %v", refusal)
	}
}

func TestParseArgsTakesCredentialsFromTheEnvironment(t *testing.T) {
	environment := map[string]string{"Token": "environment-token", "VerificationKey": "ZW52aXJvbm1lbnQta2V5"}
	cfg, err := parseArgs(
		[]string{"--port=5101", "--myceliumUrl=https://localhost:7243",
			"--issuer=VillageOS", "--audience=" + thisHandler},
		func(name string) string { return environment[name] })
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if cfg.Token != "environment-token" {
		t.Fatalf("token = %q, want the environment value", cfg.Token)
	}
	if cfg.VerificationKey != "ZW52aXJvbm1lbnQta2V5" {
		t.Fatalf("verification key = %q, want the environment value", cfg.VerificationKey)
	}
}

func TestParseArgsIgnoresCredentialsGivenAsFlags(t *testing.T) {
	cfg, err := parseArgs(
		[]string{"--port=5101", "--myceliumUrl=https://localhost:7243", "--token=flag-token", "--verificationKey=flag-key"},
		emptyEnvironment)
	if err != nil {
		t.Fatalf("unexpected error: %v", err)
	}
	if cfg.Token != "" || cfg.VerificationKey != "" {
		t.Fatalf("a credential flag was accepted: %+v", cfg)
	}
}

// Each handler is addressed by its own name, so there is no shared default left that could be right.
func TestParseArgsRefusesAVerificationKeyWithNoRecipientName(t *testing.T) {
	environment := map[string]string{"VerificationKey": "ZW52aXJvbm1lbnQta2V5"}
	read := func(name string) string { return environment[name] }

	if _, err := parseArgs(
		[]string{"--port=5101", "--myceliumUrl=https://x", "--issuer=VillageOS"}, read); err == nil {
		t.Fatal("expected an error when no recipient name was given")
	}
	if _, err := parseArgs(
		[]string{"--port=5101", "--myceliumUrl=https://x", "--audience=" + thisHandler}, read); err == nil {
		t.Fatal("expected an error when no issuer was given")
	}
}

func TestVerifyES256(t *testing.T) {
	pair := myceliumKeyPair(t)
	cases := []struct {
		name   string
		claims map[string]any
		mutate func(string) string
		wantOK bool
	}{
		{"valid", validClaims(), nil, true},
		{"expired", func() map[string]any { c := validClaims(); c["exp"] = time.Now().Unix() - 120; return c }(), nil, false},
		{"wrong issuer", func() map[string]any { c := validClaims(); c["iss"] = "Attacker"; return c }(), nil, false},
		{"addressed to another service", func() map[string]any { c := validClaims(); c["aud"] = "spring-handler"; return c }(), nil, false},
		{"a person's browser token", func() map[string]any { c := validClaims(); c["aud"] = "VosClients"; return c }(), nil, false},
		{"tampered", validClaims(), func(tok string) string { return tok + "x" }, false},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			tok := makeToken(t, pair, tc.claims)
			if tc.mutate != nil {
				tok = tc.mutate(tok)
			}
			err := verifyES256(tok, &pair.PublicKey, "VillageOS", thisHandler)
			if tc.wantOK && err != nil {
				t.Fatalf("expected valid, got %v", err)
			}
			if !tc.wantOK && err == nil {
				t.Fatal("expected invalid, got nil error")
			}
		})
	}
}

func TestVerifyES256_SignedByAnotherMycelium(t *testing.T) {
	tok := makeToken(t, myceliumKeyPair(t), validClaims())
	stranger := myceliumKeyPair(t)

	if err := verifyES256(tok, &stranger.PublicKey, "VillageOS", thisHandler); err == nil {
		t.Fatal("expected signature mismatch with a key from somewhere else")
	}
}

// Every handler holds the verification key. A checker that honoured the algorithm the token names
// would let any of them sign one.
func TestVerifyES256_RefusesTheVerificationKeyUsedAsASharedSecret(t *testing.T) {
	pair := myceliumKeyPair(t)
	forged := forgedFromTheVerificationKey(t, pair, validClaims())

	if err := verifyES256(forged, &pair.PublicKey, "VillageOS", thisHandler); err == nil {
		t.Fatal("expected a token signed with the public half as a shared secret to be refused")
	}
}

func TestVerifyES256_RefusesATokenCarryingNoSignature(t *testing.T) {
	pair := myceliumKeyPair(t)
	unsigned := encodeSegment(map[string]string{"alg": "none", "typ": "JWT"}) + "." +
		encodeSegment(validClaims()) + "."

	if err := verifyES256(unsigned, &pair.PublicKey, "VillageOS", thisHandler); err == nil {
		t.Fatal("expected a token claiming no signature to be refused")
	}
}

func TestHandleEcho(t *testing.T) {
	s := &service{cfg: config{Issuer: "VillageOS", Audience: thisHandler}, handlerID: "test-id"}
	body := `{"relationshipId":"r1","subjectName":"A","properties":{"k":1}}`
	req := httptest.NewRequest(http.MethodPost, "/handle", strings.NewReader(body))
	rec := httptest.NewRecorder()

	s.handleRelationship(rec, req)

	if rec.Code != http.StatusOK {
		t.Fatalf("status = %d", rec.Code)
	}
	var resp map[string]any
	if err := json.Unmarshal(rec.Body.Bytes(), &resp); err != nil {
		t.Fatal(err)
	}
	if resp["success"] != true || resp["relationshipId"] != "r1" {
		t.Fatalf("unexpected response: %v", resp)
	}
	if s.requests.Load() != 1 {
		t.Fatalf("request counter = %d", s.requests.Load())
	}
}

func TestRequireAuth(t *testing.T) {
	pair := myceliumKeyPair(t)
	s := &service{cfg: config{
		VerificationKey: verificationKey(t, pair),
		Issuer:          "VillageOS", Audience: thisHandler,
	}}
	guarded := s.requireAuth(func(w http.ResponseWriter, _ *http.Request) {
		w.WriteHeader(http.StatusOK)
	})

	rec := httptest.NewRecorder()
	guarded(rec, httptest.NewRequest(http.MethodPost, "/handle", nil))
	if rec.Code != http.StatusUnauthorized {
		t.Fatalf("missing token: status = %d", rec.Code)
	}

	rec = httptest.NewRecorder()
	req := httptest.NewRequest(http.MethodPost, "/handle", nil)
	req.Header.Set("Authorization", "Bearer "+makeToken(t, pair, validClaims()))
	guarded(rec, req)
	if rec.Code != http.StatusOK {
		t.Fatalf("valid token: status = %d", rec.Code)
	}
}

func postWithTokenType(t *testing.T, pair *ecdsa.PrivateKey, route, tokenType string) int {
	s := &service{cfg: config{
		VerificationKey: verificationKey(t, pair),
		Issuer:          "VillageOS", Audience: thisHandler,
		MyceliumURL:     "http://127.0.0.1:1",
	}, client: &http.Client{Timeout: time.Second}}
	claims := validClaims()
	claims["vos:token_type"] = tokenType
	req := httptest.NewRequest(http.MethodPost, route, strings.NewReader("{}"))
	req.Header.Set("Authorization", "Bearer "+makeToken(t, pair, claims))
	rec := httptest.NewRecorder()
	s.routes(&http.Server{}).ServeHTTP(rec, req)
	return rec.Code
}

func TestTheStopRouteRefusesACallToken(t *testing.T) {
	if status := postWithTokenType(t, myceliumKeyPair(t), "/shutdown", "service"); status != http.StatusForbidden {
		t.Fatalf("status = %d", status)
	}
}

func TestEachOtherGuardedRouteRefusesAStopToken(t *testing.T) {
	pair := myceliumKeyPair(t)
	for _, route := range []string{"/handle", "/demo/write-kinds", "/demo/subscribe"} {
		if status := postWithTokenType(t, pair, route, "service_stop"); status != http.StatusForbidden {
			t.Errorf("%s: status = %d", route, status)
		}
	}
}

func TestTheStopRouteAcceptsAStopToken(t *testing.T) {
	if status := postWithTokenType(t, myceliumKeyPair(t), "/shutdown", "service_stop"); status != http.StatusOK {
		t.Fatalf("status = %d", status)
	}
}

func TestHealth(t *testing.T) {
	s := &service{cfg: config{}}
	rec := httptest.NewRecorder()
	s.health(rec, httptest.NewRequest(http.MethodGet, "/health", nil))
	var resp map[string]any
	_ = json.Unmarshal(rec.Body.Bytes(), &resp)
	if resp["status"] != "Healthy" {
		t.Fatalf("health: %v", resp)
	}
	if resp["processId"] != float64(os.Getpid()) {
		t.Fatalf("health names another process: %v", resp["processId"])
	}
}

// captured records one inbound request to the mock Mycelium.
type capturedReq struct{ method, path, auth, body string }

func mockMycelium(t *testing.T, got *[]capturedReq) *httptest.Server {
	t.Helper()
	return httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		b, _ := io.ReadAll(r.Body)
		*got = append(*got, capturedReq{r.Method, r.URL.Path, r.Header.Get("Authorization"), string(b)})
		switch {
		case strings.HasSuffix(r.URL.Path, "/facts"):
			w.WriteHeader(http.StatusCreated)
			_, _ = w.Write([]byte(`{"sequenceNumber":42,"value":"active"}`))
		case strings.Contains(r.URL.Path, "/properties/") && strings.HasSuffix(r.URL.Path, "/observations"):
			w.WriteHeader(http.StatusAccepted)
		case strings.HasSuffix(r.URL.Path, "/observations"):
			w.WriteHeader(http.StatusAccepted)
			_, _ = w.Write([]byte(`{"accepted":2}`))
		case r.URL.Path == "/api/sediment":
			w.WriteHeader(http.StatusAccepted)
			_, _ = w.Write([]byte(`{"batchId":"b-1","series":1,"buckets":3,"samples":10}`))
		default:
			w.WriteHeader(http.StatusNotFound)
		}
	}))
}

func TestWriteKinds(t *testing.T) {
	var got []capturedReq
	srv := mockMycelium(t, &got)
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, Token: "tok"}, handlerID: "id", client: srv.Client()}

	seq, err := s.setFact("t1", "status", "active")
	if err != nil || seq != 42 {
		t.Fatalf("setFact: %d %v", seq, err)
	}
	if err := s.recordObservation("t1", "temperature", 21.5, "2026-06-20T14:00:00Z"); err != nil {
		t.Fatalf("recordObservation: %v", err)
	}
	n, err := s.recordObservations("t1", []observationSample{{Property: "temperature", Value: 21.7}, {Property: "flow", Value: 3.1}})
	if err != nil || n != 2 {
		t.Fatalf("recordObservations: %d %v", n, err)
	}
	res, err := s.depositSediment([]sedimentReading{{ObjectID: "t1", Property: "flow", Value: 1.0, ObservedAt: "2026-06-19T00:00:00Z"}})
	if err != nil || res.BatchID != "b-1" || res.Samples != 10 {
		t.Fatalf("depositSediment: %+v %v", res, err)
	}

	wantPaths := []string{
		"/api/things/t1/properties/status/facts",
		"/api/things/t1/properties/temperature/observations",
		"/api/things/t1/observations",
		"/api/sediment",
	}
	if len(got) != 4 {
		t.Fatalf("expected 4 requests, got %d", len(got))
	}
	for i, want := range wantPaths {
		if got[i].path != want {
			t.Fatalf("req %d path = %s, want %s", i, got[i].path, want)
		}
		if got[i].auth != "Bearer tok" {
			t.Fatalf("req %d auth = %q", i, got[i].auth)
		}
	}
	if !strings.HasPrefix(strings.TrimSpace(got[2].body), "[") {
		t.Fatalf("batch body is not a JSON array: %s", got[2].body)
	}
	if !strings.Contains(got[3].body, "observedAt") {
		t.Fatalf("sediment body missing observedAt: %s", got[3].body)
	}
	if !strings.Contains(got[3].body, `"objectId":"t1"`) {
		t.Fatalf("the sediment route reads the Thing from objectId, and the body is %s", got[3].body)
	}
}

func TestWriteKinds_Errors(t *testing.T) {
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, _ *http.Request) {
		w.WriteHeader(http.StatusMethodNotAllowed) // such as the wrong write kind for the property
	}))
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, Token: "tok"}, client: srv.Client()}

	if _, err := s.setFact("t", "p", "v"); err == nil {
		t.Fatal("expected error when fact write returns 405")
	}
	if err := s.recordObservation("t", "p", "v", ""); err == nil {
		t.Fatal("expected error when observation returns 405")
	}
	if _, err := s.depositSediment(nil); err == nil {
		t.Fatal("expected error for empty sediment batch")
	}
}

func TestSelectorSubscribe(t *testing.T) {
	type cap struct{ method, path, auth, body string }
	var got cap
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		b, _ := io.ReadAll(r.Body)
		if r.URL.Path == "/api/subscriptions" && r.Method == http.MethodPost {
			got = cap{r.Method, r.URL.Path, r.Header.Get("Authorization"), string(b)}
			w.WriteHeader(http.StatusOK)
			_, _ = w.Write([]byte(`{"subscriptionId":"s-1","watermark":42,"snapshot":{` +
				`"things":[{"id":"t1","name":"Battery-1"},{"id":"t2","name":"Inverter-7"}],` +
				`"relationships":[{"id":"r1"}]}}`))
			return
		}
		w.WriteHeader(http.StatusOK) // DELETE unsubscribe
	}))
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, Token: "tok"}, client: srv.Client()}

	sub, err := s.subscribe(sliceByTypeAndTraverse("Battery", "powers"))
	if err != nil {
		t.Fatalf("subscribe: %v", err)
	}
	if sub.SubscriptionID != "s-1" || sub.Watermark != 42 {
		t.Fatalf("bad result: %+v", sub)
	}
	if len(sub.Snapshot.Things) != 2 || len(sub.Snapshot.Relationships) != 1 {
		t.Fatalf("closure: %+v", sub.Snapshot)
	}
	if got.auth != "Bearer tok" {
		t.Fatalf("auth: %q", got.auth)
	}
	if !strings.Contains(got.body, `"types"`) || !strings.Contains(got.body, "Battery") {
		t.Fatalf("selector body missing types: %s", got.body)
	}
	if !strings.Contains(got.body, "powers") {
		t.Fatalf("selector body missing traverse: %s", got.body)
	}
	s.unsubscribe(sub.SubscriptionID)
}

// Declared by the shared site templates, so the demo slices on any seeded model.
func TestDemoSubscribeDefaultsToWhatEverySeededModelDeclares(t *testing.T) {
	var body string
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path == "/api/subscriptions" && r.Method == http.MethodPost {
			b, _ := io.ReadAll(r.Body)
			body = string(b)
			_, _ = w.Write([]byte(`{"subscriptionId":"s-1","watermark":1,"snapshot":{"things":[],"relationships":[]}}`))
			return
		}
		w.WriteHeader(http.StatusOK)
	}))
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, Token: "tok"}, client: srv.Client()}
	rec := httptest.NewRecorder()

	s.demoSubscribe(rec, httptest.NewRequest(http.MethodPost, "/demo/subscribe", strings.NewReader("{}")))

	if rec.Code != http.StatusOK {
		t.Fatalf("status = %d: %s", rec.Code, rec.Body.String())
	}
	if !strings.Contains(body, `"OpenDataSource"`) || !strings.Contains(body, `"provides"`) {
		t.Fatalf("the demo asked for something else: %s", body)
	}
}

// A refused slice is answered as the platform gave it, so the person trying the example reads the platform's words.
func TestDemoSubscribePassesARefusalThroughAsGiven(t *testing.T) {
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		w.Header().Set("Content-Type", "application/json")
		w.WriteHeader(http.StatusBadRequest)
		_, _ = w.Write([]byte(`{"error":"no Thing is named Battery"}`))
	}))
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, Token: "tok"}, client: srv.Client()}
	rec := httptest.NewRecorder()

	s.demoSubscribe(rec, httptest.NewRequest(http.MethodPost, "/demo/subscribe", strings.NewReader(`{"type":"Battery"}`)))

	if rec.Code != http.StatusBadRequest {
		t.Fatalf("status = %d, want the platform's 400", rec.Code)
	}
	if rec.Body.String() != `{"error":"no Thing is named Battery"}` {
		t.Fatalf("the refusal was reworded: %s", rec.Body.String())
	}
}

// The broker's liveness monitor removes a registration after repeated failed health checks, unless the broker supervises the service.
func TestShutdownDoesNotAskTheBrokerToWithdraw(t *testing.T) {
	var got []capturedReq
	srv := mockMycelium(t, &got)
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, Token: "tok"}, handlerID: "h-1", client: srv.Client()}

	s.shutdown(&http.Server{})

	if len(got) != 0 {
		t.Fatalf("a service cannot deregister itself, so shutdown must not try; broker received %+v", got)
	}
}

var aMoment = time.Date(2026, 10, 2, 12, 0, 0, 0, time.UTC)

func tokenExpiring(at time.Time) string {
	part := func(text string) string { return base64.RawURLEncoding.EncodeToString([]byte(text)) }
	claims := fmt.Sprintf(`{"sub":"a-service","exp":%d}`, at.Unix())
	return part(`{"alg":"ES256"}`) + "." + part(claims) + "." + part("not-a-signature")
}

const aKeyPrefix = "vos_sk_0123456789"
const aKey = aKeyPrefix + "abcdefghijklmnop"

type presentedExchange struct {
	method, path, contentType, authorization string
	form                                     map[string][]string
}

// expiresIn of zero answers with no lifetime.
type keyExchange struct {
	presented []presentedExchange
	answer    func() (status int, token string, expiresIn int)
}

func (exchange *keyExchange) serve(t *testing.T) *httptest.Server {
	t.Helper()
	return httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path != "/oauth/token" {
			t.Errorf("unexpected call to %s", r.URL.Path)
		}
		_ = r.ParseForm()
		exchange.presented = append(exchange.presented, presentedExchange{
			r.Method, r.URL.Path, r.Header.Get("Content-Type"), r.Header.Get("Authorization"), r.PostForm})
		status, token, expiresIn := exchange.answer()
		w.WriteHeader(status)
		switch {
		case status != http.StatusOK:
			_, _ = fmt.Fprint(w, `{"error":"invalid_client","error_description":"The key is not known."}`)
		case expiresIn == 0:
			_, _ = fmt.Fprintf(w, `{"access_token":%q,"token_type":"Bearer"}`, token)
		default:
			_, _ = fmt.Fprintf(w, `{"access_token":%q,"token_type":"Bearer","expires_in":%d}`, token, expiresIn)
		}
	}))
}

func granting(token string, expiresIn int) func() (int, string, int) {
	return func() (int, string, int) { return http.StatusOK, token, expiresIn }
}

func TestParseArgsReadsAnAPIKeyFromTheEnvironmentAndNeverFromAFlag(t *testing.T) {
	arguments := []string{"--port=5101", "--myceliumUrl=https://localhost:7243", "--apiKey=flag-key"}
	fromTheEnvironment, _ := parseArgs(arguments, func(name string) string {
		return map[string]string{"ApiKey": "environment-key"}[name]
	})
	fromAFlag, _ := parseArgs(arguments, emptyEnvironment)

	if fromTheEnvironment.APIKey != "environment-key" || fromAFlag.APIKey != "" {
		t.Fatalf("key from the environment = %q, from a flag = %q", fromTheEnvironment.APIKey, fromAFlag.APIKey)
	}
}

func TestAKeyIsTheClientOfTheClientCredentialsGrantAndTheTokenIsHeld(t *testing.T) {
	exchange := &keyExchange{answer: granting("a-token", 300)}
	srv := exchange.serve(t)
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, APIKey: aKey}, client: srv.Client(), now: func() time.Time { return aMoment }}

	for range 3 {
		if token, err := s.token(); err != nil || token != "a-token" {
			t.Fatalf("token = %q, %v", token, err)
		}
	}

	if len(exchange.presented) != 1 {
		t.Fatalf("the key is exchanged once and the token held; exchanges = %d", len(exchange.presented))
	}
	sent := exchange.presented[0]
	basic := "Basic " + base64.StdEncoding.EncodeToString([]byte(aKeyPrefix+":"+aKey))
	if sent.method != http.MethodPost || sent.contentType != "application/x-www-form-urlencoded" || sent.authorization != basic {
		t.Fatalf("method = %q, media type = %q, authorization = %q", sent.method, sent.contentType, sent.authorization)
	}
	if len(sent.form) != 1 || len(sent.form["grant_type"]) != 1 || sent.form["grant_type"][0] != "client_credentials" {
		t.Fatalf("form = %v, want only the client_credentials grant", sent.form)
	}
}

func TestAHeldTokenIsExchangedAgainShortlyBeforeItRunsOut(t *testing.T) {
	now := aMoment
	exchange := &keyExchange{answer: granting("a-token", 300)}
	srv := exchange.serve(t)
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, APIKey: aKey}, client: srv.Client(), now: func() time.Time { return now }}

	for range 3 {
		if _, err := s.token(); err != nil {
			t.Fatalf("token: %v", err)
		}
		now = now.Add(280 * time.Second)
	}

	if len(exchange.presented) != 3 {
		t.Fatalf("twenty seconds from running out is inside the half minute a token is replaced in; exchanges = %d", len(exchange.presented))
	}
}

func TestTheTokenIsHeldForTheLifetimeTheAnswerStatesNotTheOneItCarries(t *testing.T) {
	for _, expiresIn := range []int{120, 600} {
		now := aMoment
		exchange := &keyExchange{answer: granting(tokenExpiring(aMoment.Add(5*time.Minute)), expiresIn)}
		srv := exchange.serve(t)
		s := &service{cfg: config{MyceliumURL: srv.URL, APIKey: aKey}, client: srv.Client(), now: func() time.Time { return now }}

		_, _ = s.token()
		now = aMoment.Add(time.Duration(expiresIn-31) * time.Second)
		_, _ = s.token()
		heldUntilShortlyBefore := len(exchange.presented)
		now = aMoment.Add(time.Duration(expiresIn-30) * time.Second)
		_, _ = s.token()
		srv.Close()

		if heldUntilShortlyBefore != 1 || len(exchange.presented) != 2 {
			t.Fatalf("expires_in %d: exchanges before the lead = %d, after = %d, want 1 and 2",
				expiresIn, heldUntilShortlyBefore, len(exchange.presented))
		}
	}
}

func TestAnAnswerThatStatesNoLifetimeIsNotHeld(t *testing.T) {
	exchange := &keyExchange{answer: granting("a-token", 0)}
	srv := exchange.serve(t)
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, APIKey: aKey}, client: srv.Client()}

	if _, err := s.token(); err == nil || !strings.Contains(err.Error(), "no lifetime") {
		t.Fatalf("err = %v, want a refusal naming the missing lifetime", err)
	}
}

func TestARefusedKeySaysWhatThePlatformAnswered(t *testing.T) {
	exchange := &keyExchange{answer: func() (int, string, int) { return http.StatusUnauthorized, "", 0 }}
	srv := exchange.serve(t)
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, APIKey: aKey}, client: srv.Client()}

	if _, err := s.token(); err == nil || !strings.Contains(err.Error(), "401") {
		t.Fatalf("err = %v, want the status the platform answered", err)
	}
}

func TestAnAnswerCarryingNoTokenIsNotHeld(t *testing.T) {
	exchange := &keyExchange{answer: granting("", 300)}
	srv := exchange.serve(t)
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL, APIKey: aKey}, client: srv.Client()}

	if _, err := s.token(); err == nil || !strings.Contains(err.Error(), "no token") {
		t.Fatalf("err = %v, want a refusal saying the answer carries no token", err)
	}
}

func TestParseArgsRefusesAKeyAndATokenTogether(t *testing.T) {
	both := func(name string) string {
		return map[string]string{"ApiKey": "vos_ak_example", "Token": "a-launch-token"}[name]
	}

	if _, err := parseArgs([]string{"--port=5101", "--myceliumUrl=https://x"}, both); err == nil {
		t.Fatal("expected an error when both ApiKey and Token were given")
	}
}

func TestWithNeitherAKeyNorATokenNoCallIsMadeAndTheServiceSaysSo(t *testing.T) {
	calls := 0
	srv := httptest.NewServer(http.HandlerFunc(func(http.ResponseWriter, *http.Request) { calls++ }))
	defer srv.Close()
	s := &service{cfg: config{MyceliumURL: srv.URL}, handlerID: "id", client: srv.Client()}

	said := s.registration()

	if calls != 0 {
		t.Fatalf("a call carrying no credential is always refused, and %d were made", calls)
	}
	if !strings.Contains(said, "ApiKey") || !strings.Contains(said, "Token") {
		t.Fatalf("the service said %q, which names neither setting", said)
	}
}

func TestUsageNamesTheKeyAmongTheCredentials(t *testing.T) {
	if !strings.Contains(usage, "ApiKey") {
		t.Fatal("the usage text does not name ApiKey")
	}
}

type brokerAnswer struct {
	status     int
	retryAfter string
}

// brokerRefusing answers the calls to path with the refusals in turn and takes every call after them.
func brokerRefusing(t *testing.T, path string, refusals ...brokerAnswer) (*httptest.Server, *atomic.Int32) {
	t.Helper()
	var asked atomic.Int32
	srv := httptest.NewServer(http.HandlerFunc(func(w http.ResponseWriter, r *http.Request) {
		if r.URL.Path == path {
			if n := int(asked.Add(1)); n <= len(refusals) {
				if refusals[n-1].retryAfter != "" {
					w.Header().Set("Retry-After", refusals[n-1].retryAfter)
				}
				w.WriteHeader(refusals[n-1].status)
				return
			}
		}
		if r.URL.Path == "/oauth/token" {
			_, _ = fmt.Fprint(w, `{"access_token":"a-token","token_type":"Bearer","expires_in":300}`)
		}
	}))
	t.Cleanup(srv.Close)
	return srv, &asked
}

func registering(srv *httptest.Server, waited *[]time.Duration) *service {
	return &service{cfg: config{Port: 5101, MyceliumURL: srv.URL, Token: "a-launch-token"}, handlerID: thisHandler,
		client: srv.Client(), wait: func(pause time.Duration) { *waited = append(*waited, pause) }}
}

type failingFirst struct {
	failure error
	then    http.RoundTripper
	failed  bool
}

func (f *failingFirst) RoundTrip(r *http.Request) (*http.Response, error) {
	if !f.failed {
		f.failed = true
		return nil, f.failure
	}
	return f.then.RoundTrip(r)
}

func TestBug8768_ARegistrationRefusedWith503IsAskedAgainAndTheSecondIsTaken(t *testing.T) {
	srv, asked := brokerRefusing(t, "/api/mycelium/register", brokerAnswer{status: http.StatusServiceUnavailable})
	var waited []time.Duration

	said := registering(srv, &waited).registration()

	if asked.Load() != 2 || !strings.HasPrefix(said, "registered with mycelium") {
		t.Fatalf("asked %d times and said %q; want the second registration taken", asked.Load(), said)
	}
	if want := []time.Duration{time.Second}; fmt.Sprint(waited) != fmt.Sprint(want) {
		t.Fatalf("waited %v, want %v", waited, want)
	}
}

func TestBug8768_TheWaitIsTheRetryAfterTheBrokerNamesCappedAtFiveMinutes(t *testing.T) {
	srv, _ := brokerRefusing(t, "/api/mycelium/register",
		brokerAnswer{http.StatusServiceUnavailable, "7"}, brokerAnswer{http.StatusServiceUnavailable, "3600"})
	var waited []time.Duration

	registering(srv, &waited).registration()

	if want := []time.Duration{7 * time.Second, 5 * time.Minute}; fmt.Sprint(waited) != fmt.Sprint(want) {
		t.Fatalf("waited %v, want %v", waited, want)
	}
}

func TestBug8768_WithNoRetryAfterTheWaitDoublesFromOneSecondUpToFiveMinutes(t *testing.T) {
	refusals := make([]brokerAnswer, 10)
	for i := range refusals {
		refusals[i] = brokerAnswer{status: http.StatusServiceUnavailable}
	}
	srv, _ := brokerRefusing(t, "/api/mycelium/register", refusals...)
	var waited []time.Duration

	registering(srv, &waited).registration()

	want := []time.Duration{}
	for _, seconds := range []int{1, 2, 4, 8, 16, 32, 64, 128, 256, 300} {
		want = append(want, time.Duration(seconds)*time.Second)
	}
	if fmt.Sprint(waited) != fmt.Sprint(want) {
		t.Fatalf("waited %v, want %v", waited, want)
	}
}

func TestBug8768_A408AndA429AreAskedAgainLikeA503(t *testing.T) {
	for _, status := range []int{http.StatusRequestTimeout, http.StatusTooManyRequests, http.StatusBadGateway} {
		t.Run(strconv.Itoa(status), func(t *testing.T) {
			srv, asked := brokerRefusing(t, "/api/mycelium/register", brokerAnswer{status: status})
			var waited []time.Duration

			said := registering(srv, &waited).registration()

			if asked.Load() != 2 || !strings.HasPrefix(said, "registered with mycelium") {
				t.Fatalf("asked %d times and said %q; want the second registration taken", asked.Load(), said)
			}
		})
	}
}

func TestBug8768_AKeyExchangeRefusedWith503IsAskedAgain(t *testing.T) {
	srv, asked := brokerRefusing(t, "/oauth/token", brokerAnswer{status: http.StatusServiceUnavailable})
	var waited []time.Duration
	s := registering(srv, &waited)
	s.cfg.APIKey = aKey

	said := s.registration()

	if asked.Load() != 2 || !strings.HasPrefix(said, "registered with mycelium") {
		t.Fatalf("the key was exchanged %d times and the service said %q; want the second exchange taken", asked.Load(), said)
	}
}

func TestBug8768_ARefusedConnectionIsAskedAgain(t *testing.T) {
	srv, asked := brokerRefusing(t, "/api/mycelium/register")
	var waited []time.Duration
	s := registering(srv, &waited)
	refused := &net.OpError{Op: "dial", Net: "tcp", Err: os.NewSyscallError("connect", syscall.ECONNREFUSED)}
	s.client = &http.Client{Transport: &failingFirst{failure: refused, then: srv.Client().Transport}}

	said := s.registration()

	if asked.Load() != 1 || !strings.HasPrefix(said, "registered with mycelium") {
		t.Fatalf("the broker was reached %d times and the service said %q; want the second ask taken", asked.Load(), said)
	}
}

func TestBug8768_A4xxTheBrokerWouldGiveAgainIsReportedAndNotAskedAgain(t *testing.T) {
	for _, status := range []int{http.StatusBadRequest, http.StatusUnauthorized, http.StatusForbidden, http.StatusNotFound} {
		t.Run(strconv.Itoa(status), func(t *testing.T) {
			srv, asked := brokerRefusing(t, "/api/mycelium/register", brokerAnswer{status: status})
			var waited []time.Duration

			said := registering(srv, &waited).registration()

			if asked.Load() != 1 || !strings.HasPrefix(said, "registration failed") || len(waited) != 0 {
				t.Fatalf("asked %d times, waited %v and said %q; want one ask, reported", asked.Load(), waited, said)
			}
		})
	}
}

func TestBug8768_ARefusedCertificateIsReportedAndNotAskedAgain(t *testing.T) {
	srv, asked := brokerRefusing(t, "/api/mycelium/register")
	var waited []time.Duration
	s := registering(srv, &waited)
	certificate := errors.New("tls: failed to verify certificate: x509: certificate signed by unknown authority")
	s.client = &http.Client{Transport: &failingFirst{failure: certificate, then: srv.Client().Transport}}

	said := s.registration()

	if asked.Load() != 0 || !strings.Contains(said, "certificate") || len(waited) != 0 {
		t.Fatalf("the broker was reached %d times, waited %v and said %q; want the certificate reported", asked.Load(), waited, said)
	}
}
