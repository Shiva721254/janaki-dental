"""Synthetic read-fixture parity tests (no HTTP server or external service)."""

import unittest
from urllib.parse import urlencode

from fixture_server import PATIENT_A, PATIENT_B, patient_result


class PatientSearchTests(unittest.TestCase):
    def test_exact_name_preserves_canonical_record(self):
        status, patients = patient_result(urlencode({"search": "  synthetic   PATIENT a  "}))
        self.assertEqual(200, status)
        self.assertEqual(1, len(patients))
        self.assertEqual(PATIENT_A, patients[0]["patientId"])
        self.assertEqual("Synthetic Patient A", patients[0]["fullName"])
        self.assertTrue(patients[0]["isActive"])

    def test_normalized_name_returns_only_matching_patient(self):
        status, patients = patient_result(urlencode({"search": "sYnThEtIc patient B"}))
        self.assertEqual(200, status)
        self.assertEqual([PATIENT_B], [patient["patientId"] for patient in patients])
        self.assertFalse(patients[0]["isActive"])

    def test_search_does_not_expand_scope(self):
        for search in ("Synthetic Patient", "Patient A", "DEMO-001", "Synthetic Unknown"):
            with self.subTest(search=search):
                self.assertEqual((200, []), patient_result(urlencode({"search": search})))

    def test_invalid_queries_are_rejected(self):
        for search in ("", "   ", "Synthetic\nPatient A", "Z" * 201):
            with self.subTest(search=search), self.assertRaises(ValueError):
                patient_result(urlencode({"search": search}))

    def test_deliberate_fixture_error_is_unchanged(self):
        status, payload = patient_result(urlencode({"search": "Synthetic unavailable"}))
        self.assertEqual(503, status)
        self.assertEqual({"error": "Synthetic API data unavailable"}, payload)

    def test_malformed_probe_returns_http_success_with_duplicate_clinic_number(self):
        query = urlencode({"search": "Synthetic unavailable"})
        status, patients = patient_result(query, malformed_patient=True)
        self.assertEqual(200, status)
        self.assertEqual([PATIENT_A, PATIENT_B], [row["patientId"] for row in patients])
        self.assertEqual(["DEMO-001", " demo-001 "], [row["clinicNumber"] for row in patients])
        self.assertEqual({"DEMO-001"}, {row["clinicNumber"].strip().upper() for row in patients})

    def test_malformed_probe_mode_does_not_change_other_queries(self):
        for search in ("Synthetic Patient A", "synthetic   patient b", "Patient A", "Synthetic Unknown"):
            with self.subTest(search=search):
                query = urlencode({"search": search})
                self.assertEqual(patient_result(query), patient_result(query, malformed_patient=True))


if __name__ == "__main__":
    unittest.main()
