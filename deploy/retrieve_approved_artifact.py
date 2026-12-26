"""One-shot Janaki staging handoff; no Docker, deployment, or recurring job."""
import base64
import hashlib
import http.client
import json
import os
import ssl
import subprocess
import tempfile
import time
from contextlib import closing
from pathlib import Path
from urllib.parse import urlsplit

APP = "6410504"
INSTALLATION = 197892752
REPO_ID = 1507784736
REPO = "Shiva721254/janaki-dental"
RUN = 52018336145
ARTIFACT = 17939786611
COMMIT = "88cd9be5f5d6b83fed7e8f2207bdf99ce8f8b2e1"
SIZE = 100198704
DIGEST = "6da52702328bd9492a4621d46ea440bbd435416029f7cefc458230612f608f6f"
STATE = Path("/var/lib/janaki-release-reader")
PREFIX = "/repos/" + REPO + "/actions"
NAME = f"janaki-public-preview-{COMMIT}-attempt-1"


def require(condition, label):
    if not condition:
        raise ValueError(label)


def b64(data):
    return base64.urlsafe_b64encode(data).rstrip(b"=")


def jwt_message(now):
    header = b64(b'{"alg":"RS256","typ":"JWT"}')
    payload = b64(json.dumps({"iat": now - 60, "exp": now + 240, "iss": APP}).encode())
    return header + b"." + payload


def signed_assertion(key):
    message = jwt_message(int(time.time()))
    result = subprocess.run(["/usr/bin/openssl", "dgst", "-sha256", "-sign", str(key)],
                            input=message, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL,
                            check=True, timeout=10)
    return (message + b"." + b64(result.stdout)).decode("ascii")


def api(method, path, credential, payload=None):
    headers = {"Authorization": "Bearer " + credential, "Accept": "application/vnd.github+json",
               "User-Agent": "janaki-release-reader", "X-GitHub-Api-Version": "2022-11-28",
               "Content-Type": "application/json"}
    with closing(http.client.HTTPSConnection("api.github.com", timeout=30,
                                             context=ssl.create_default_context())) as client:
        client.request(method, path, body=None if payload is None else json.dumps(payload), headers=headers)
        response = client.getresponse()
        data = response.read(1024 * 1024 + 1)
        require(len(data) <= 1024 * 1024, "API response too large")
        return response.status, response.getheader("Location"), data


def api_json(method, path, credential, expected=200, payload=None):
    status, _, data = api(method, path, credential, payload)
    require(status == expected, "unexpected GitHub API status")
    return json.loads(data)


def issue_token(key):
    return api_json("POST", f"/app/installations/{INSTALLATION}/access_tokens",
                    signed_assertion(key), 201,
                    {"repository_ids": [REPO_ID], "permissions": {"actions": "read"}})


def check_permissions(token_record):
    require(token_record["permissions"] == {"actions": "read", "metadata": "read"},
            "unexpected installation permissions")


def check_repositories(record):
    repos = record["repositories"]
    require(record["total_count"] == 1 and len(repos) == 1, "unexpected repository scope")
    require(repos[0]["id"] == REPO_ID and repos[0]["full_name"] == REPO, "wrong repository")


def check_run(record):
    require(record["id"] == RUN and record["run_attempt"] == 1, "wrong run or attempt")
    require(record["head_sha"] == COMMIT and record["head_branch"] == "develop", "wrong source")
    require(record["head_repository"]["id"] == REPO_ID, "wrong source repository")
    require(record["event"] == "push" and record["path"] == ".github/workflows/ci.yml", "wrong trigger")
    require(record["status"] == "completed" and record["conclusion"] == "success", "CI not successful")


def check_artifact(record):
    require(record["id"] == ARTIFACT and record["name"] == NAME, "wrong artifact")
    require(record["expired"] is False and record["size_in_bytes"] == SIZE, "expired or wrong size")
    require(record["digest"] == "sha256:" + DIGEST, "unexpected digest")
    run = record["workflow_run"]
    require(run["id"] == RUN and run["head_sha"] == COMMIT, "wrong artifact run")
    require(run["repository_id"] == REPO_ID and run["head_repository_id"] == REPO_ID, "wrong artifact repo")
    require(run["head_branch"] == "develop", "wrong artifact branch")


def download_target(location):
    url = urlsplit(location)
    require(url.scheme == "https" and url.hostname is not None, "invalid storage URL")
    require(not url.username and not url.password and url.port in (None, 443), "invalid storage authority")
    require(url.hostname.endswith(".blob.core.windows.net"), "unreviewed storage host")
    require(not url.fragment, "unexpected storage fragment")
    return url.hostname, url.path + ("?" + url.query if url.query else "")


def copy_checked(source, target, size, digest):
    count, checksum = 0, hashlib.sha256()
    while chunk := source.read(1024 * 1024):
        count += len(chunk)
        require(count <= size, "archive exceeds approved size")
        checksum.update(chunk)
        target.write(chunk)
    require(count == size and checksum.hexdigest() == digest, "archive integrity mismatch")


def quarantine(response, directory):
    final = directory / (NAME + ".zip")
    require(not os.path.lexists(final), "archive already exists")
    descriptor, temporary = tempfile.mkstemp(dir=directory, prefix=".retrieval-")
    try:
        with os.fdopen(descriptor, "wb") as stream:
            copy_checked(response, stream, SIZE, DIGEST)
            stream.flush()
            os.fsync(stream.fileno())
        os.link(temporary, final)  # Atomic, no replacement of existing evidence.
    finally:
        os.unlink(temporary)
    return final


def download(location):
    host, path = download_target(location)
    with closing(http.client.HTTPSConnection(host, timeout=60, context=ssl.create_default_context())) as client:
        client.request("GET", path, headers={"User-Agent": "janaki-release-reader"})
        response = client.getresponse()
        require(response.status == 200, "storage response not successful")
        require(response.getheader("Content-Encoding") in (None, "identity"), "unexpected encoding")
        return quarantine(response, STATE)


def retrieve(token):
    check_repositories(api_json("GET", "/installation/repositories", token))
    check_run(api_json("GET", f"{PREFIX}/runs/{RUN}", token))
    check_artifact(api_json("GET", f"{PREFIX}/artifacts/{ARTIFACT}", token))
    status, location, _ = api("GET", f"{PREFIX}/artifacts/{ARTIFACT}/zip", token)
    require(status == 302 and location, "missing GitHub download redirect")
    return download(location)


def key_path():
    require(os.name == "posix" and os.geteuid() != 0, "must run without root privileges")
    import pwd
    require(pwd.getpwuid(os.geteuid()).pw_name == "janaki-release-reader", "wrong service identity")
    require(not os.access("/run/docker.sock", os.W_OK), "unexpected Docker access")
    return Path(os.environ["CREDENTIALS_DIRECTORY"]) / "app.pem"


def main():
    os.umask(0o077)
    record = issue_token(key_path())
    token = record["token"]
    try:
        check_permissions(record)
        final = retrieve(token)
    finally:
        require(api("DELETE", "/installation/token", token)[0] == 204, "token revocation not confirmed")
    print(f"Verified archive quarantined: {final.name}; no deployment performed.")


if __name__ == "__main__":
    try:
        main()
    except Exception as error:
        # Never render an exception URL, token, or API response body.
        print("Retrieval stopped safely:", type(error).__name__)
        raise SystemExit(1) from None

