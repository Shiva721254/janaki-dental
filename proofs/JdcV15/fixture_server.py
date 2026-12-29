"""Disposable JDC-V15 static WASM and synthetic read-only fixture server."""

import argparse
import json
import unicodedata
from datetime import date
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qsl, unquote, urlsplit

HOST = "127.0.0.1"
PORT = 18746
FIRST = "2026-12-27"
NEXT = "2026-12-28"
START = f"{FIRST}T04:15:00Z"
PATIENT_A = "00000000-0000-4000-8000-000000000001"
PATIENT_B = "00000000-0000-4000-8000-000000000002"
RESTRICTED = "00000000-0000-4000-8000-000000000003"


def patient(patient_id, number, name, active):
    return {
        "patientId": patient_id, "clinicNumber": number, "fullName": name,
        "phone": None, "dateOfBirth": None, "notesNonClinical": "",
        "isActive": active, "rowVersion": 1, "createdUtc": START, "updatedUtc": START,
    }


def appointment(number, patient_id, day, hour, chair, status):
    return {
        "appointmentId": f"00000000-0000-4000-8000-0000000001{number:02d}",
        "patientId": patient_id, "dentistAccountId": "00000000-0000-0000-0000-000000000000",
        "treatmentId": None, "chairNumber": chair, "status": status, "rowVersion": 1,
        "startUtc": f"{day}T{hour:02d}:15:00Z", "endUtc": f"{day}T{hour:02d}:45:00Z",
    }


PATIENTS = {
    "Synthetic Patient A": patient(PATIENT_A, "DEMO-001", "Synthetic Patient A", True),
    "Synthetic Patient B": patient(PATIENT_B, "DEMO-002", "Synthetic Patient B", False),
}
APPOINTMENTS = {
    FIRST: [
        appointment(1, PATIENT_A, FIRST, 4, 1, "scheduled"),
        appointment(2, RESTRICTED, FIRST, 5, 2, "cancelled"),
        appointment(3, PATIENT_B, FIRST, 6, 1, "completed"),
    ],
    NEXT: [appointment(4, PATIENT_A, NEXT, 4, 3, "scheduled")],
}


def is_api(path):
    decoded = unquote(path).lower()
    return decoded == "/api" or decoded.startswith("/api/")


def query_value(query, expected):
    pairs = parse_qsl(query, keep_blank_values=True, strict_parsing=True, max_num_fields=1)
    if len(pairs) != 1 or pairs[0][0] != expected or not pairs[0][1].strip():
        raise ValueError("Invalid fixture query")
    return pairs[0][1]


def unavailable_patient_result(malformed_patient):
    if not malformed_patient:
        return 503, {"error": "Synthetic API data unavailable"}
    first = patient(PATIENT_A, "DEMO-001", "Synthetic Patient A", True)
    duplicate = patient(PATIENT_B, " demo-001 ", "Synthetic Patient B", False)
    return 200, [first, duplicate]


def patient_result(query, malformed_patient=False):
    search = query_value(query, "search")
    if search == "Synthetic unavailable":
        return unavailable_patient_result(malformed_patient)
    normalized = normalized_patient_name(search)
    match = next((record for name, record in PATIENTS.items() if name.lower() == normalized), None)
    return 200, [match] if match is not None else []


def normalized_patient_name(search):
    if any(unicodedata.category(character) == "Cc" for character in search):
        raise ValueError("Invalid fixture name")
    name = " ".join(unicodedata.normalize("NFC", search).split())
    if not name or len(name.encode("utf-16-le")) // 2 > 200:
        raise ValueError("Invalid fixture name")
    return name.lower()


def appointment_result(query):
    day = query_value(query, "clinicDate")
    if date.fromisoformat(day).isoformat() != day:
        raise ValueError("Expected ISO clinic date")
    return 200, APPOINTMENTS.get(day, [])


class FixtureHandler(SimpleHTTPRequestHandler):
    def __init__(self, *args, malformed_patient=False, **kwargs):
        self.routes = {
            "/api/v1/patients": partial(patient_result, malformed_patient=malformed_patient),
            "/api/v1/appointments": appointment_result,
        }
        super().__init__(*args, **kwargs)

    def do_GET(self):
        target = urlsplit(self.path)
        if is_api(target.path):
            return self.read_api(target)
        return super().do_GET()

    def do_HEAD(self):
        if is_api(urlsplit(self.path).path):
            return self.send_error(405)
        return super().do_HEAD()

    def read_api(self, target):
        if "Authorization" in self.headers or "Cookie" in self.headers:
            return self.send_json(400, {"error": "Fixture credentials not permitted"})
        route = self.routes.get(target.path)
        if route is None:
            return self.send_json(404, {"error": "Fixture route not found"})
        try:
            status, payload = route(target.query)
        except ValueError:
            return self.send_json(400, {"error": "Invalid fixture query"})
        self.send_json(status, payload)

    def send_json(self, status, payload):
        body = json.dumps(payload, separators=(",", ":")).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def end_headers(self):
        if is_api(getattr(self, "path", "").partition("?")[0]):
            self.send_header("Cache-Control", "no-store, no-cache, must-revalidate")
            self.send_header("Pragma", "no-cache")
        super().end_headers()

    def send_head(self):
        path = Path(self.translate_path(self.path)).resolve()
        if not path.is_relative_to(Path(self.directory).resolve()):
            return self.send_error(404)
        return super().send_head()

    def list_directory(self, path):
        return self.send_error(404)

    def log_message(self, format, *args):
        # Do not log request paths or caller-provided queries.
        pass


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--directory", required=True, type=Path)
    parser.add_argument("--malformed-patient", action="store_true")
    options = parser.parse_args()
    webroot = options.directory.resolve(strict=True)
    if not (webroot / "index.html").is_file():
        parser.error("Expected published fixture webroot with index.html")
    handler = partial(FixtureHandler, directory=str(webroot), malformed_patient=options.malformed_patient)
    with ThreadingHTTPServer((HOST, PORT), handler) as server:
        server.serve_forever()


if __name__ == "__main__":
    main()
