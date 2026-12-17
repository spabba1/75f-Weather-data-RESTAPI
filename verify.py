"""Black-box API tests. Run from the repository root after dotnet build."""
import json, os, subprocess, tempfile, time, socket
from concurrent.futures import ThreadPoolExecutor
from urllib.request import urlopen, Request
from urllib.error import HTTPError

with socket.socket() as sock:
    sock.bind(("127.0.0.1", 0))
    origin = "http://127.0.0.1:" + str(sock.getsockname()[1])

def request(path, body=None):
    data = json.dumps(body).encode() if body else None
    try:
        with urlopen(Request(origin + path, data, {"Content-Type": "application/json"}), timeout=8) as r:
            return r.status, json.load(r), r.headers.get("Location")
    except HTTPError as e:
        return e.code, None, None

with tempfile.TemporaryDirectory() as tmp:
    env = dict(os.environ, WeatherDb=os.path.join(tmp, "test.db"), ASPNETCORE_URLS=origin)
    server = subprocess.Popen(["dotnet", "bin/Debug/net8.0/WeatherApi.dll"], env=env)
    try:
        for _ in range(100):
            try:
                if request("/health")[0] == 200:
                    break
            except OSError:
                time.sleep(.1)
        else:
            raise RuntimeError("API failed to start")
        path = "/stations/dfw/observations"
        sample = dict(observedAt="2026-06-01T00:00:00Z", temperatureC=22, humidity=45)
        with ThreadPoolExecutor(6) as pool:
            responses = list(pool.map(lambda _: request(path, sample), range(6)))
        assert sorted(r[0] for r in responses) == [200]*5+[201], responses
        location = next(r[2] for r in responses if r[0] == 201)
        assert request(location)[1]["temperatureC"] == 22
        assert request(path, dict(sample, temperatureC=21))[0] == 409
        assert request(path, dict(sample, humidity=101))[0] == 400
        assert request(path, {"humidity": 40})[0] == 400
        assert request(path, dict(sample, observedAt="2026-05-31T19:00:00-05:00"))[0] == 200
        assert request(path, dict(sample, observedAt="2026-06-02T00:00:00Z", temperatureC=32))[0] == 201
        query = "/stations/DFW/summary?from=2026-06-01T00:00:00Z&to=2026-06-02T00:00:00Z"
        summary = request(query)[1]
        assert summary["count"] == 1 and summary["averageC"] == 22
        assert request(query.replace("06-02", "06-03"))[1]["averageC"] == 27
        assert request(query.replace("DFW", "NYC"))[1]["averageC"] is None
        assert request(query.replace("06-02", "08-02"))[0] == 400
        print("API checks passed")
    finally:
        server.terminate()
        server.wait(timeout=10)
