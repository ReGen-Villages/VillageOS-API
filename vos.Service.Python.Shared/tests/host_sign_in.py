import base64
import time

import jwt
from cryptography.hazmat.primitives.asymmetric import ec
from cryptography.hazmat.primitives.serialization import Encoding, PublicFormat

from vos_service import Config


class HostSignIn:
    """A signing key made by the test itself, so a test host checks each call's token as a running service does."""

    issuer = "VillageOS"
    audience = "service-under-test"

    def __init__(self):
        self.key = ec.generate_private_key(ec.SECP256R1())

    def verification_key(self) -> str:
        return base64.b64encode(self.key.public_key().public_bytes(Encoding.DER, PublicFormat.SubjectPublicKeyInfo)).decode()

    def keyed(self, config: Config) -> Config:
        config.verification_key = self.verification_key()
        config.issuer, config.audience = self.issuer, self.audience
        return config

    def token(self, token_type: str | None = None) -> str:
        now = int(time.time())
        claims = {"iss": self.issuer, "aud": self.audience, "sub": "mycelium", "iat": now, "nbf": now, "exp": now + 300}
        if token_type is not None:
            claims["vos:token_type"] = token_type
        return jwt.encode(claims, self.key, algorithm="ES256")

    def headers(self, token_type: str | None = None) -> dict:
        return {"Authorization": f"Bearer {self.token(token_type)}"}
