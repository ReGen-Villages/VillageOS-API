from __future__ import annotations

import base64

import jwt
from cryptography.hazmat.primitives.serialization import load_der_public_key
from fastapi import HTTPException, Request

from .config import Config

STOP_TOKEN_TYPE = "service_stop"


def verifier(config: Config, *, for_the_stop_route: bool = False):
    """A FastAPI dependency checking a bearer token against `config`.

    With no verification key every call is refused. Issuer, recipient name and expiry are validated allowing 30
    seconds of clock difference, mirroring ServiceTokenValidator. `config` is read on each call, so a key set after
    the service started is honoured.

    The accepted algorithm is named rather than taken from the token. A checker that honoured the
    token's own claim would accept a token signed with this public key used as a plain shared
    secret, which is a value every handler holds.

    The stop route takes only a stop token and every other route refuses one, as the .NET handlers do.
    """

    def verify_request(request: Request) -> None:
        if not config.verification_key:
            raise HTTPException(status_code=401, detail="no verification key is set, so no token can be checked")
        auth = request.headers.get("authorization", "")
        if not auth.startswith("Bearer "):
            raise HTTPException(status_code=401, detail="missing bearer token")
        try:
            claims = jwt.decode(
                auth[len("Bearer "):],
                key=load_der_public_key(base64.b64decode(config.verification_key)),
                algorithms=["ES256"],
                issuer=config.issuer,
                audience=config.audience,
                leeway=30,
            )
        except jwt.PyJWTError as exc:
            raise HTTPException(status_code=401, detail=str(exc)) from exc
        if (claims.get("vos:token_type") == STOP_TOKEN_TYPE) != for_the_stop_route:
            raise HTTPException(status_code=403, detail="this route does not take this kind of token")

    return verify_request
