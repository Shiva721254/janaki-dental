"""Read-only combined inspection. A match never confers release authority."""
from protected_handoff import inspect_handoff
from release_baseline import compare_baseline


def inspect_preflight(directory_fd, pins, expected, observed):
    """Match baseline evidence and pinned approval using the same evidence inspection."""
    compare_baseline(expected, observed)
    inspect_handoff(directory_fd, pins, expected_previous_image=expected.previous_image)
