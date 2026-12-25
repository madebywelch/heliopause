"""Run with python3 -B -m unittest discover -s Tools/Review."""
import concurrent.futures
from http.client import HTTPConnection
import json
from pathlib import Path
import subprocess
import sys
import tempfile
from threading import Thread
import unittest
from unittest.mock import patch

import serve


CLI = str(Path(__file__).with_name("heliosphere.py"))


class GalleryTest(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        base = Path(directory.name)
        self.root = base / "gallery"
        self.notes = base / "private/notes.json"
        (self.root / "media").mkdir(parents=True)
        (self.root / "index.html").write_text("review")
        (self.root / "media/clip.mp4").write_bytes(b"0123456789")
        self.http = serve.server(self.root, self.notes, 0)
        self.addCleanup(self.http.server_close)
        thread = Thread(target=self.http.serve_forever, args=(.01,))
        thread.start()
        self.addCleanup(thread.join)
        self.addCleanup(self.http.shutdown)
        quiet = patch.object(serve.Handler, "log_message", lambda *_: None)
        quiet.start()
        self.addCleanup(quiet.stop)
        self.origin = f"http://127.0.0.1:{self.http.server_port}"
        self.item = dict(id="forward-1", title="View", team="Cabin", status="change",
                         x=.25, y=1, time=1.75, text="Check glare")

    def request(self, code, path="/feedback", method="GET", body=None, **headers):
        conn = HTTPConnection("127.0.0.1", self.http.server_port, timeout=3)
        try:
            conn.request(method, path, body, headers)
            result = conn.getresponse()
            self.assertEqual(result.status, code)
            return result.read(), result.headers
        finally:
            conn.close()

    def post(self, code=200, **changes):
        data, _ = self.request(code, "/feedback", "POST", json.dumps(self.item | changes),
                               **{"Content-Type": "application/json", "Origin": self.origin})
        if code == 200:
            return json.loads(data)

    def cli(self, *args, success=True):
        result = subprocess.run([sys.executable, "-B", CLI, "--port", str(self.http.server_port), *args],
                                capture_output=True, text=True, timeout=5)
        self.assertEqual(result.returncode, 0 if success else 1, result.stderr)
        return json.loads(result.stdout) if success else result.stderr

    def publish(self, ident="bow", *, options=None, revision=None):
        path = self.notes.parent / (ident + ".json")
        path.write_text(json.dumps(dict(id=ident, team="Lighting", question="Which lights?",
                                        options=options or [{"id":"warm","label":"Warm"},
                                                            {"id":"cool","label":"Cool"}],
                                        recommended="warm")))
        args = [] if revision is None else ["--revision", str(revision)]
        return self.cli("publish", path, *args)

    def decide(self, expected=200, **changes):
        data = dict(id="bow", revision=1, option="warm") | changes
        raw, _ = self.request(expected, "/decide", "POST", json.dumps(data),
                              **{"Content-Type":"application/json","Origin":self.origin})
        return json.loads(raw)

    def test_browser_stream(self):
        conn = HTTPConnection("127.0.0.1", self.http.server_port, timeout=4)
        self.addCleanup(conn.close)
        conn.request("GET", "/events")
        stream = conn.getresponse()
        self.addCleanup(stream.close)
        self.assertEqual(stream.headers.get_content_type(), "text/event-stream")

        def next_event():
            line = stream.readline()
            self.assertTrue(line.startswith(b"data: "))
            self.assertEqual(stream.readline(), b"\n")
            return json.loads(line[6:])

        first = next_event()
        self.assertEqual(first["inbox"], {"version": 0, "items": []})
        self.publish()
        self.assertEqual(next_event()["inbox"]["items"][0]["id"], "bow")
        self.decide()
        self.assertEqual(next_event()["inbox"]["items"][0]["choice"], "warm")
        self.post()
        self.assertNotEqual(next_event()["feedback"], first["feedback"])
        self.assertEqual(self.cli("feedback")[self.item["id"]],self.item)
        (self.root / "gallery.html").write_text("revision")
        self.assertNotEqual(next_event()["page"], first["page"])
        self.request(403, "/events", Origin="https://unrelated.example")

    def test_sound_preview(self):
        (self.root / "media/storm.wav").write_bytes(b"RIFF0000WAVE")
        data, headers = self.request(206, "/media/storm.wav", Range="bytes=8-")
        self.assertEqual(headers["Content-Type"], "audio/wav")
        self.assertEqual(data, b"WAVE")
        self.request(404, "/storm.wav")
        self.request(404, "/media/../storm.wav")

    def test_live_inbox(self):
        empty, headers = self.request(200, "/inbox")
        self.assertEqual(json.loads(empty), {"version":0,"items":[]})
        self.request(304, "/inbox", **{"If-None-Match":headers["ETag"]})
        first = self.publish()
        self.assertIsNone(first["choice"])
        self.assertEqual((first["revision"], first["reason"], first["note"]), (1, "", ""))
        current, updated = self.request(200, "/inbox", **{"If-None-Match":headers["ETag"]})
        self.assertNotEqual(headers["ETag"], updated["ETag"])
        self.assertEqual(json.loads(current), self.cli("list"))
        choice = self.decide(note="Warm, please")
        self.assertEqual(choice["items"][0], self.cli("inspect", "bow"))
        self.assertEqual(choice["version"], 2)
        self.assertEqual(self.decide(revision=2), choice)
        changed = self.decide(revision=2, note="Less contrast")
        self.assertEqual(changed["items"][0]["revision"], 3)
        self.assertEqual(self.decide(409, revision=2)["items"], changed["items"])
        undone = self.decide(revision=3, option=None)
        answer = undone["items"][0]
        self.assertEqual((answer["revision"], answer["choice"], answer["note"]), (4, None, "Less contrast"))
        self.assertIn("409", self.cli("close", "bow", "--revision", "3", success=False))
        closed = self.cli("withdraw", "bow", "--revision", "4")
        self.assertTrue(closed["closed"])
        self.assertEqual(self.cli("list"), {"version":5, "items":[]})
        self.assertEqual(self.cli("inspect","bow"), closed)
        self.decide(409, revision=5)
        again = self.publish(revision=5)
        self.assertEqual((again["revision"], again["note"]), (6, ""))
        self.assertNotIn("closed", again)
        self.assertFalse(self.notes.exists())

    def test_media_publish(self):
        png = b"\x89PNG\r\n\x1a\n" + b"png-test"
        (self.notes.parent / "new.png").write_bytes(png)
        (self.root / "media/new.png").write_bytes(b"gallery")
        item = self.publish(options=[dict(id="warm",label="Warm",image="new.png"),
                                     dict(id="cool",label="Cool",image="media/new.png")])
        image = item["options"][0]["image"]
        self.assertTrue(image.startswith("media/decision-"))
        self.assertEqual(self.request(200, "/" + image)[0], png)
        self.assertEqual(item["options"][1]["image"], "media/new.png")
        self.assertEqual(self.request(200, "/media/new.png")[0], b"gallery")
        self.assertNotIn("uploads", self.cli("inspect","bow"))
        self.assertIn("409", self.cli("publish", self.notes.parent/"bow.json", success=False))
        self.publish("only", options=[dict(id="warm",label="Single",image="new.png")])
        self.assertEqual(len(list((self.root / "media").glob("decision-*"))), 1)

    def test_revisions_order_answers_across_questions(self):
        first = self.publish("first")
        second = self.publish("second")
        self.decide(id="first", revision=first["revision"], note="initial")
        self.decide(id="first", revision=3, note="edited")
        updated = self.decide(id="second", revision=second["revision"])
        self.assertEqual([i["revision"] for i in updated["items"]], [4, 5])
        self.assertEqual(updated["version"], 5)

    def test_invalid_inbox_edits(self):
        self.publish()
        for changes in [dict(option="missing"), dict(option=[]), dict(note=0), dict(revision=True),
                        dict(note="x"*4001), dict(extra=True), dict(id="../secret")]:
            self.decide(400, **changes)
        path = self.notes.parent / "bad.json"
        valid = dict(id="invalid", team="Cabin", question="Light?", recommended="lamp",
                     options=[dict(id="lamp",label="Turn on")])
        for bad in [valid | dict(recommended="missing"), valid | dict(options=valid["options"]*2),
                    valid | dict(options=[]), valid | dict(team=""), valid | dict(question=4)]:
            path.write_text(json.dumps(bad))
            self.cli("publish", path, success=False)
        (self.notes.parent / "bad.jpg").write_text("text")
        (self.notes.parent / "link.jpg").symlink_to(self.notes.parent / "bad.jpg")
        for name in ("media/../../secret.png", "media/missing.png", "../private/link.jpg",
                     "https://example.org/image.png", "bad.jpg", "link.jpg", "media/clip.mp4"):
            valid["options"][0]["image"] = name
            path.write_text(json.dumps(valid))
            self.cli("publish", path, success=False)
        self.assertEqual(self.cli("list")["version"], 1)
        self.assertFalse(list((self.root / "media").glob("decision-*")))
        for route in ("/publish", "/close"):
            self.request(403, route, "POST", "{}", Origin=self.origin, **{"X-Heliosphere-CLI":"1"})

    def test_browser_and_cli_race(self):
        self.publish()
        def answer(option):
            conn = HTTPConnection("127.0.0.1", self.http.server_port, timeout=3)
            try:
                conn.request("POST", "/decide", json.dumps(dict(id="bow",revision=1,option=option)),
                             {"Content-Type":"application/json","Origin":self.origin})
                reply = conn.getresponse()
                reply.read()
                return reply.status
            finally:
                conn.close()
        with concurrent.futures.ThreadPoolExecutor(5) as pool:
            tasks = [pool.submit(self.publish, f"new-{i}") for i in range(3)]
            statuses = list(pool.map(answer, ("warm","cool")))
            for task in tasks:
                task.result()
        self.assertEqual(sorted(statuses), [200,409])
        state = self.cli("list")
        self.assertEqual((state["version"], len(state["items"])), (5,4))
        self.assertEqual(serve.read_inbox(self.http.inbox), state)
        revision = self.cli("inspect", "bow")["revision"]
        with patch.object(serve.os, "replace", side_effect=OSError("full disk")):
            self.decide(500, revision=revision, option=None)
        self.assertEqual(self.cli("list"), state)
        self.http.inbox.write_text("corrupt")
        self.decide(500, revision=2, option=None)
        self.assertEqual(self.http.inbox.read_text(), "corrupt")

    def test_feedback(self):
        self.assertEqual(self.http.server_address[0], "127.0.0.1")
        self.assertEqual(json.loads(self.request(200)[0]), {})
        self.assertEqual(self.post(), {"forward-1": self.item})
        self.post(id="other", status="keep", x=None, y=None, time=None)
        self.post(status="", text="a" * 4000)
        self.assertEqual(self.post(text="", status="")["forward-1"]["x"], .25)
        result = self.post(text="", status="", x=None, y=None, time=None)
        self.assertEqual(list(result), ["other"])
        self.assertEqual(result, json.loads(self.notes.read_bytes()))
        self.assertEqual(result, json.loads(self.request(200)[0]))
        self.assertEqual(self.post(id="other", status="drop", text="")["other"]["status"], "drop")

    def test_reject_bad_data(self):
        for change in [dict(id="../file"), dict(status="yes"), dict(text="x"*4001), dict(team=1),
                       dict(x=True), dict(x=1.1), dict(y=-1), dict(y=float("nan")), dict(time=-1),
                       dict(time=float("inf")), dict(title=[]), dict(unexpected=True)]:
            self.post(400, **change)
        self.request(413, "/feedback", "POST", "x"*65537, **{"Content-Type": "application/json"})
        self.request(415, "/feedback", "POST", "{}")
        self.request(400, "/feedback", "POST", "{", **{"Content-Type": "application/json"})
        self.assertFalse(self.notes.exists())

    def test_origin(self):
        for headers in [{"Host":"other.invalid"}, {"Origin":"null"}, {"Origin":"http://localhost:999"},
                        {"Sec-Fetch-Site":"cross-site"}]:
            self.request(403, "/feedback", "POST", json.dumps(self.item),
                         **{"Content-Type":"application/json", **headers})
        self.assertFalse(self.notes.exists())

    def test_static(self):
        self.assertEqual(self.request(200, "/")[0], b"review")
        for page in serve.PAGES:
            (self.root / page).write_text("sample")
            self.assertEqual(self.request(200, "/" + page + "?v=4")[0], b"sample")
        for ext in serve.MEDIA:
            (self.root / ("media/test file" + ext)).write_bytes(b"123")
            self.assertEqual(self.request(200, "/media/test%20file" + ext)[0], b"123")
        private = self.notes.parent / "secret.jpg"
        private.write_bytes(b"private")
        (self.root / "media/leak.jpg").symlink_to(private)
        (self.root / "media/info.txt").write_text("hidden")
        for path in ["/media/leak.jpg", "/media/../index.html", "/media/%2e%2e/%2E%2E/private/secret.jpg",
                     "/media/info.txt", "/media/", "/notes.json", "/media/%00.jpg", "/"]:
            self.request(404, path, "POST", "{}")
            if path != "/":
                self.request(404, path)

    def test_video(self):
        path = "/media/clip.mp4"
        data, headers = self.request(200, path, "HEAD")
        self.assertEqual((data, headers["Content-Length"], headers["Accept-Ranges"]), (b"", "10", "bytes"))
        for interval, expected in [("1-3", b"123"), ("7-", b"789"), ("-2", b"89"), ("9-20", b"9")]:
            data, headers = self.request(206, path, Range="bytes=" + interval)
            self.assertEqual(data, expected)
            self.assertEqual(int(headers["Content-Length"]), len(expected))
            self.assertTrue(headers["Content-Range"].endswith("/10"))
        for interval in ["11-", "4-1", "-0", "-", "1-3,4-5"]:
            self.assertEqual(self.request(416, path, Range="bytes="+interval)[1]["Content-Range"], "bytes */10")

    def test_concurrent_updates(self):
        with concurrent.futures.ThreadPoolExecutor(4) as pool:
            list(pool.map(lambda i: self.post(id=str(i)), range(15)))
        self.assertEqual(len(json.loads(self.request(200)[0])), 15)

    def test_preserve_notes(self):
        self.post()
        previous = self.notes.read_bytes()
        self.request(400, "/feedback", "POST", '{"id":"forward-1"}', **{"Content-Type":"application/json"})
        with patch.object(serve.os, "replace", side_effect=OSError("full disk")):
            self.post(500, id="second")
        self.assertEqual(self.notes.read_bytes(), previous)
        self.assertEqual(list(self.notes.parent.iterdir()), [self.notes])
        self.notes.write_text("broken")
        self.post(500)
        self.assertEqual(self.notes.read_text(), "broken")
        self.notes.unlink()
        self.notes.symlink_to(self.root / "index.html")
        self.post(500)
        self.assertEqual((self.root / "index.html").read_text(), "review")
        with self.assertRaises(ValueError):
            serve.server(self.root, self.root / "notes.json", 0)


if __name__ == "__main__":
    unittest.main()
