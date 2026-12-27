"""Offline baseline comparison only. Observations must come from an independent trusted operator."""
import re
from dataclasses import dataclass

IMAGE = re.compile(r"sha256:[0-9a-f]{64}")
DIGEST = re.compile(r"[0-9a-f]{64}")
PROJECT = "janaki-public-preview"
SERVICE = "public-web"
DESTINATION = "janaki-dev.sannasoft.com"
MEMORY_BYTES = 512 * 1024 * 1024


@dataclass(frozen=True)
class BaselineExpectation:
    previous_image: str
    compose_sha256: str


@dataclass(frozen=True)
class BaselineObservation:
    running_image: str
    current_tag_image: str
    rollback_image: str
    compose_sha256: str
    project: str
    service: str
    destination: str
    running: bool
    published_port_count: int
    memory_bytes: int


def require(condition, reason):
    if not condition:
        raise ValueError(reason)


def _valid_digest(value, pattern):
    return type(value) is str and pattern.fullmatch(value) is not None


def _check_expected(expected):
    require(type(expected) is BaselineExpectation, "invalid baseline expectation")
    require(_valid_digest(expected.previous_image, IMAGE), "invalid previous image pin")
    require(_valid_digest(expected.compose_sha256, DIGEST), "invalid Compose pin")


def _check_target(observed):
    require(type(observed) is BaselineObservation, "invalid baseline observation")
    require(type(observed.project) is str and observed.project == PROJECT, "wrong project")
    require(type(observed.service) is str and observed.service == SERVICE, "wrong service")
    require(type(observed.destination) is str and observed.destination == DESTINATION, "wrong destination")


def _check_images(expected, observed):
    for image in (observed.running_image, observed.current_tag_image, observed.rollback_image):
        require(_valid_digest(image, IMAGE) and image == expected.previous_image,
                "previous image identity mismatch")


def _check_runtime(expected, observed):
    require(_valid_digest(observed.compose_sha256, DIGEST) and
            observed.compose_sha256 == expected.compose_sha256, "Compose digest mismatch")
    require(observed.running is True, "service not running")
    require(type(observed.published_port_count) is int and observed.published_port_count == 0,
            "unexpected published ports")
    require(type(observed.memory_bytes) is int and observed.memory_bytes == MEMORY_BYTES,
            "unexpected memory limit")


def compare_baseline(expected, observed):
    """Raise on inconsistent supplied evidence. Nothing is authorized, changed or queried."""
    _check_expected(expected)
    _check_target(observed)
    _check_images(expected, observed)
    _check_runtime(expected, observed)
