import pytest

from vos_service import Config, parse_args, usage

THIS_HANDLER = "python-echo-handler"


def test_parse_args_reads_the_standard_flags_and_defaults_nothing():
    cfg = parse_args(["--port=5103", "--myceliumUrl=https://localhost:7243/"], {})
    assert cfg.port == 5103
    assert cfg.mycelium_url == "https://localhost:7243"
    assert cfg.issuer == ""
    assert cfg.audience == ""


def test_parse_args_refuses_a_verification_key_with_no_recipient_name():
    """Each handler is addressed by its own name, so no shared default could be right."""
    environment = {"VerificationKey": "ZW52aXJvbm1lbnQta2V5"}
    assert parse_args(
        ["--port=5103", "--myceliumUrl=https://x", "--issuer=VillageOS"], environment) is None
    assert parse_args(
        ["--port=5103", "--myceliumUrl=https://x", f"--audience={THIS_HANDLER}"], environment) is None


def test_parse_args_takes_credentials_from_the_environment():
    cfg = parse_args(
        ["--port=5103", "--myceliumUrl=https://localhost:7243",
         "--issuer=VillageOS", f"--audience={THIS_HANDLER}"],
        {"Token": "environment-token", "VerificationKey": "ZW52aXJvbm1lbnQta2V5"},
    )
    assert cfg.token == "environment-token"
    assert cfg.verification_key == "ZW52aXJvbm1lbnQta2V5"


def test_parse_args_ignores_credentials_given_as_flags():
    cfg = parse_args(
        ["--port=5103", "--myceliumUrl=https://localhost:7243",
         "--token=flag-token", "--verificationKey=flag-key"],
        {},
    )
    assert cfg.token is None
    assert cfg.verification_key is None


def test_parse_args_refuses_a_port_outside_the_range_and_a_missing_flag():
    assert parse_args(["--port=0", "--myceliumUrl=https://x"], {}) is None
    assert parse_args(["--port=70000", "--myceliumUrl=https://x"], {}) is None
    assert parse_args(["--port=abc", "--myceliumUrl=https://x"], {}) is None
    assert parse_args(["--port=5103"], {}) is None
    assert parse_args(["--myceliumUrl=https://x"], {}) is None


def test_parse_args_leaves_the_platforms_limits_unset_when_none_is_given():
    cfg = parse_args(["--port=5103", "--myceliumUrl=https://x"], {})
    assert cfg.service_call_limit_seconds is None
    assert cfg.passed_on_request_limit_seconds is None


def test_parse_args_reads_the_platforms_limits_as_whole_seconds():
    cfg = parse_args(
        ["--port=5103", "--myceliumUrl=https://x",
         "--serviceCallLimitSeconds=15", "--passedOnRequestLimitSeconds=30"], {})
    assert cfg.service_call_limit_seconds == 15
    assert cfg.passed_on_request_limit_seconds == 30


@pytest.mark.parametrize("seconds", ["0", "-30", "+30", "2.5", "thirty", "", "٣٠"])
def test_parse_args_starts_with_no_limit_when_a_limit_is_unusable(seconds):
    cfg = parse_args(
        ["--port=5103", "--myceliumUrl=https://x",
         f"--serviceCallLimitSeconds={seconds}", f"--passedOnRequestLimitSeconds={seconds}"], {})
    assert cfg is not None
    assert cfg.service_call_limit_seconds is None
    assert cfg.passed_on_request_limit_seconds is None


def test_usage_names_the_platforms_limits():
    assert "--serviceCallLimitSeconds" in usage("app.py")
    assert "--passedOnRequestLimitSeconds" in usage("app.py")


def test_a_service_that_was_not_given_its_flags_is_the_empty_config():
    assert Config().port == 0


def test_usage_tells_the_reader_to_launch_through_the_virtual_environment():
    assert ".venv/bin/python app.py" in usage("app.py")


def test_usage_names_the_program_it_was_asked_about():
    assert ".venv/bin/python service.py" in usage("service.py")


def test_parse_args_reads_an_api_key_from_the_environment_and_never_from_a_flag():
    arguments = ["--port=5103", "--myceliumUrl=https://localhost:7243", "--apiKey=flag-key"]
    assert parse_args(arguments, {"ApiKey": "environment-key"}).api_key == "environment-key"
    assert parse_args(arguments, {}).api_key is None


def test_usage_names_the_key_among_the_credentials():
    assert "ApiKey" in usage("app.py")


STANDARD_FLAGS = ["--port=5103", "--myceliumUrl=https://localhost:7243"]


@pytest.mark.parametrize("given, read", [([], 60), (["--registrationCheckSeconds=10"], 10)])
def test_bug8767_registration_check_seconds_is_read_and_is_sixty_when_not_set(given, read):
    assert parse_args(STANDARD_FLAGS + given, {}).registration_check_seconds == read


@pytest.mark.parametrize("unusable", ["ten", "0", "-5"])
def test_bug8767_an_unusable_registration_check_is_read_as_sixty_and_named_in_a_warning(unusable, capsys):
    assert parse_args(STANDARD_FLAGS + [f"--registrationCheckSeconds={unusable}"], {}).registration_check_seconds == 60
    warning = capsys.readouterr().err
    assert "--registrationCheckSeconds" in warning and unusable in warning


def test_bug8767_usage_names_the_registration_check():
    assert "--registrationCheckSeconds" in usage("app.py")
