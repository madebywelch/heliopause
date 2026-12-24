"""Loopback Heliosphere inbox and review gallery."""
import argparse
import base64
from hashlib import sha256
import json
import math
import os
from pathlib import Path
import re
from select import select
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from tempfile import NamedTemporaryFile
from threading import Condition
from urllib.parse import unquote


PAGES = {"lighting.html": "text/html", "frame-times.csv": "text/csv",
         "gallery.html": "text/html", "inbox.js": "text/javascript", "inbox.css": "text/css",
         "index.html": "text/html", "style.css": "text/css",
         "app.js": "text/javascript", "live.js": "text/javascript", "catalog.js": "text/javascript"}
MEDIA = {".csv": "text/csv", ".png": "image/png", ".jpg": "image/jpeg", ".webp": "image/webp", ".mp4": "video/mp4", ".wav": "audio/wav"}
SLUG = re.compile(r"[a-zA-Z0-9][a-zA-Z0-9_-]{0,127}")


def validate(item):
    if not isinstance(item, dict) or item.keys() - {"id", "status", "text", "title", "team", "x", "y", "time"}:
        raise ValueError("Unexpected feedback fields")
    if not {"id", "status", "text"} <= item.keys():
        raise ValueError("Missing feedback fields")
    for field in ("id", "status", "text", "title", "team"):
        if not isinstance(item.get(field, ""), str):
            raise ValueError(f"{field} must be a string")
    if not SLUG.fullmatch(item["id"]):
        raise ValueError("Invalid item id")
    if item["status"] not in ("", "keep", "change", "drop") or len(item["text"]) > 4000:
        raise ValueError("Invalid status or note length")
    for field in ("x", "y", "time"):
        value = item.get(field)
        if value is None:
            continue
        if (type(value) not in (int, float) or not math.isfinite(value) or
                value < 0 or (field != "time" and value > 1)):
            raise ValueError(f"Invalid {field}")


def feedback(path, item=None):
    if path.is_symlink():
        raise ValueError("Notes cannot be a symlink")
    notes = json.loads(path.read_bytes()) if path.exists() else {}
    if not isinstance(notes, dict):
        raise ValueError("Expected a feedback map")
    for key, note in notes.items():
        validate(note)
        if key != note["id"]:
            raise ValueError("Inconsistent item id")
    if item is None:
        return notes
    if item["status"] or item["text"].strip() or item.get("x") is not None or item.get("time") is not None:
        notes[item["id"]] = item
    else:
        notes.pop(item["id"], None)
    save(path, notes)
    return notes


def save(path, data):
    atomic_write(path, json.dumps(data, indent=2, allow_nan=False).encode())


def atomic_write(path, data):
    temp = NamedTemporaryFile("wb", dir=path.parent, delete=False)
    try:
        with temp:
            temp.write(data)
            temp.flush()
            os.fsync(temp.fileno())
        os.replace(temp.name, path)
        # Also persist the directory entry that now points at the new file.
        directory = os.open(path.parent, os.O_RDONLY | os.O_DIRECTORY)
        try:
            os.fsync(directory)
        finally:
            os.close(directory)
    finally:
        Path(temp.name).unlink(missing_ok=True)


def text(value, field, required=False):
    if not isinstance(value, str) or len(value) > 4000 or (required and not value.strip()):
        raise ValueError(f"Invalid {field}")
    return value


def slug(value):
    if not isinstance(value, str) or not SLUG.fullmatch(value):
        raise ValueError("Invalid question or option ID")
    return value


def media_path(name):
    if (not isinstance(name, str) or not name.startswith("media/") or
            any(part in ("", ".", "..") for part in name.split("/")) or
            any(char in name for char in "\\%?#\0") or
            Path(name).suffix.lower() not in (".jpg", ".png", ".webp")):
        raise ValueError("Expected a gallery image under media/")
    return name


def check_question(item):
    slug(item.get("id"))
    for field in ("team", "question", "context", "reason"):
        text(item.get(field), field, field in ("team", "question"))
    options = item.get("options")
    if not isinstance(options, list) or not 1 <= len(options) <= 12:
        raise ValueError("Provide 1 to 12 options")
    ids = set()
    for option in options:
        if not isinstance(option, dict) or option.keys() - {"id", "label", "detail", "image"}:
            raise ValueError("Invalid option fields")
        ids.add(slug(option.get("id")))
        text(option.get("label"), "label", True)
        text(option.get("detail", ""), "detail")
        if "image" in option:
            media_path(option["image"])
    if len(ids) != len(options):
        raise ValueError("Duplicate option ID")
    for key in ("recommended", "choice"):
        if item.get(key) is not None and slug(item[key]) not in ids:
            raise ValueError(f"{key} must refer to an option")
    text(item.get("note"), "note")


def read_inbox(path):
    if path.is_symlink():
        raise ValueError("Inbox cannot be a symlink")
    if not path.exists():
        return {"version": 0, "items": []}
    state = json.loads(path.read_bytes())
    if (not isinstance(state, dict) or type(state.get("version")) != int or
            state["version"] < 0 or not isinstance(state.get("items"), list)):
        raise ValueError("Invalid inbox")
    seen = set()
    for item in state["items"]:
        if (not isinstance(item, dict) or type(item.get("revision")) != int or
                not 1 <= item["revision"] <= state["version"] or
                type(item.get("closed", False)) != bool):
            raise ValueError("Invalid revision or state")
        check_question(item)
        if item["id"] in seen:
            raise ValueError("Duplicate inbox item")
        seen.add(item["id"])
    return state


def snapshot(state):
    return {"version": state["version"], "items": [i for i in state["items"] if not i.get("closed")]}


def store_images(root, options, uploads):
    # Upload bodies never specify filesystem paths. Existing gallery images can
    # be referenced directly, but only new content-addressed files are written.
    pending = {}
    for option in options:
        option.setdefault("detail", "")
        if "image" not in option:
            continue
        name = option["image"]
        if option["id"] in uploads:
            encoded = uploads.pop(option["id"])
            if not isinstance(encoded, str):
                raise ValueError("Invalid upload")
            raw = base64.b64decode(encoded, validate=True)
            ext = Path(name).suffix.lower()
            if not ((ext == ".png" and raw.startswith(b"\x89PNG\r\n\x1a\n")) or
                    (ext == ".jpg" and raw.startswith(b"\xff\xd8\xff")) or
                    (ext == ".webp" and raw[:4] == b"RIFF" and raw[8:12] == b"WEBP")):
                raise ValueError("Expected a PNG, JPG or WebP image")
            target = f"media/decision-{sha256(raw).hexdigest()}{ext}"
            pending[target] = raw
            option["image"] = target
        else:
            path = root / name
            if path.resolve() != path or not path.is_file():
                raise ValueError(f"Missing gallery image: {name}")
    if uploads:
        raise ValueError("Unreferenced image upload")
    for name, raw in pending.items():
        path = root / name
        if path.resolve() != path:
            raise ValueError("Gallery media must not be a symlink")
        path.parent.mkdir(exist_ok=True)
        if not path.exists():
            atomic_write(path, raw)
        elif not path.is_file() or path.read_bytes() != raw:
            raise ValueError("Refusing to replace a gallery image")


class Conflict(Exception):
    pass


def change(state, action, request, root):
    if not isinstance(request, dict):
        raise ValueError("Expected an object")
    ident = slug(request.get("id"))
    item = next((i for i in state["items"] if i["id"] == ident), None)
    expected = request.get("revision")
    if expected is not None and (type(expected) != int or expected < 1):
        raise ValueError("Invalid revision")
    if (item and expected != item["revision"]) or (not item and expected is not None):
        raise Conflict("Revision changed. Refresh before editing.")
    if action == "/publish":
        if request.keys() - {"id", "revision", "team", "question", "context", "options",
                             "recommended", "reason", "uploads"}:
            raise ValueError("Unexpected question fields")
        uploads = request.pop("uploads", {})
        if not isinstance(uploads, dict):
            raise ValueError("Invalid uploads")
        request.setdefault("reason", "")
        request.setdefault("context", "")
        request.setdefault("recommended", None)
        request.update(choice=None, note="")
        check_question(request)
        store_images(root, request["options"], uploads)
        if item is None:
            item = {}
            state["items"].append(item)
        else:
            item.pop("closed", None)
        item.update(request)
    else:
        if not item or item.get("closed"):
            raise Conflict("Question unavailable")
        if action == "/close":
            if request.keys() != {"id", "revision"}:
                raise ValueError("Invalid close request")
            item["closed"] = True
        else:
            if "option" not in request or request.keys() - {"id", "revision", "option", "note"}:
                raise ValueError("Expected option and optional note")
            choice = request["option"]
            if choice is not None and slug(choice) not in {o["id"] for o in item["options"]}:
                raise ValueError("Unknown option")
            note = text(request.get("note", item["note"]), "note")
            if choice == item["choice"] and note == item["note"]:
                return None
            item.update(choice=choice, note=note)
    # A revision identifies the item's last change across the whole inbox.
    # Unrelated edits leave its concurrency token valid.
    state["version"] += 1
    item["revision"] = state["version"]
    return item


def byte_range(header, size):
    match = re.fullmatch(r"bytes=([0-9]{0,19})-([0-9]{0,19})", header)
    if not match or not size:
        raise ValueError
    left, right = match.groups()
    start = int(left) if left else max(0, size-int(right))
    end = min(size-1, int(right)) if left and right else size-1
    if start > end:
        raise ValueError
    return start, end


class Handler(BaseHTTPRequestHandler):
    timeout = 15

    def allowed(self):
        port = self.server.server_port
        host = self.headers.get("Host")
        origin = self.headers.get("Origin")
        if (len(self.headers.get_all("Host", [])) != 1 or
                host not in (f"127.0.0.1:{port}", f"localhost:{port}") or
                len(self.headers.get_all("Origin", [])) > 1 or
                origin not in (None, f"http://{host}") or
                self.headers.get("Sec-Fetch-Site") in ("cross-site", "same-site")):
            self.send_error(403)
            return False
        return True

    def end_headers(self):
        self.send_header("Cache-Control", "no-store")
        self.send_header("X-Content-Type-Options", "nosniff")
        self.send_header("Cross-Origin-Resource-Policy", "same-origin")
        self.send_header("X-Frame-Options", "DENY")
        super().end_headers()

    def log_request(self, code="-", size="-"):
        if code != 304:
            super().log_request(code, size)

    def inbox(self, route, request=None):
        try:
            with self.server.lock:
                try:
                    state = read_inbox(self.server.inbox)
                except (ValueError, OverflowError, RecursionError) as error:
                    raise OSError("Invalid inbox file") from error
                result = None
                if self.command == "POST":
                    result = change(state, route, request, self.server.root)
                    if result is not None:
                        save(self.server.inbox, state)
                        self.server.lock.notify_all()
                elif route != "/inbox":
                    ident = slug(route.removeprefix("/inbox/"))
                    result = next((i for i in state["items"] if i["id"] == ident), None)
                    if result is None:
                        return self.json_response({"error": "Unknown ID"}, 404)
        except Conflict as error:
            return self.json_response({"error": str(error), **snapshot(state)}, 409)
        except (ValueError, OverflowError, RecursionError) as error:
            return self.json_response({"error": str(error)}, 400)
        except OSError as error:
            self.log_error("Inbox unavailable: %s", error)
            return self.json_response({"error": "Cannot read or update local inbox"}, 500)
        if route in ("/inbox", "/decide"):
            result = snapshot(state)
        etag = f'"{state["version"]}"'
        if self.command != "POST" and self.headers.get("If-None-Match") == etag:
            self.send_response(304)
            self.send_header("ETag", etag)
            return self.end_headers()
        self.json_response(result, etag=etag)

    def notes(self, item=None):
        try:
            with self.server.lock:
                data = feedback(self.server.notes, item)
                if item is not None:
                    self.server.lock.notify_all()
        except (ValueError, OverflowError, RecursionError, OSError) as error:
            self.log_error("Feedback unavailable: %s", error)
            return self.send_error(500, "Cannot access the notes file")
        self.json_response(data)

    def json_response(self, data, status=200, etag=None):
        payload = json.dumps(data, separators=(",", ":")).encode()
        self.send_response(status)
        if etag:
            self.send_header("ETag", etag)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(payload)))
        self.end_headers()
        if self.command != "HEAD":
            self.wfile.write(payload)

    def do_POST(self):
        if not self.allowed():
            return
        if self.path not in ("/feedback", "/decide", "/publish", "/close"):
            return self.send_error(404)
        if self.path in ("/publish", "/close") and (
                self.headers.get("X-Heliosphere-CLI") != "1" or "Origin" in self.headers):
            return self.send_error(403)
        if self.headers.get_content_type() != "application/json":
            return self.send_error(415)
        length = self.headers.get("Content-Length", "")
        if ("Transfer-Encoding" in self.headers or len(self.headers.get_all("Content-Length", [])) != 1
                or not re.fullmatch("[0-9]{1,8}", length)):
            return self.send_error(400)
        limit = 32 * 1024 * 1024 if self.path == "/publish" else 65536
        if int(length) > limit:
            return self.send_error(413)
        try:
            payload = self.rfile.read(int(length))
            if len(payload) != int(length):
                return self.send_error(400)
            item = json.loads(payload)
            if self.path == "/feedback":
                validate(item)
        except (ValueError, OverflowError, RecursionError):
            return self.json_response({"error": "Invalid JSON or feedback"}, 400)
        if self.path == "/feedback":
            return self.notes(item)
        self.inbox(self.path, item)

    def events(self):
        self.send_response(200)
        self.send_header("Content-Type", "text/event-stream")
        self.end_headers()
        if self.command == "HEAD":
            return
        previous = None
        # Wake on writes. Check exported media and changed client files even
        # when nobody has voted. Never hold a writer up for a slow reader.
        watched = [self.server.root / name for name in (*PAGES, "media/storm-before.wav", "media/storm-after.wav")]
        def stamp(path):
            try:
                return path.lstat().st_mtime_ns
            except FileNotFoundError:
                return 0

        try:
            # There is no request body. Readability signals a closed reader.
            while not select([self.connection], [], [], 0)[0]:
                with self.server.lock:
                    current = (stamp(self.server.inbox), stamp(self.server.notes),
                               tuple(stamp(path) for path in watched))
                    if current == previous:
                        self.server.lock.wait(1)
                        continue
                    data = {"feedback": str(current[1]), "page": str(current[2])}
                    if not previous or current[0] != previous[0]:
                        data["inbox"] = snapshot(read_inbox(self.server.inbox))
                self.wfile.write(b"data: " + json.dumps(data, separators=(",", ":")).encode() + b"\n\n")
                previous = current
        except (ConnectionError, TimeoutError):
            pass
        except (ValueError, OSError, OverflowError, RecursionError) as error:
            self.log_error("Live updates unavailable: %s", error)

    def do_GET(self):
        if not self.allowed():
            return
        url = unquote(self.path.partition("?")[0])
        if url == "/events":
            return self.events()
        if url == "/feedback":
            return self.notes()
        if url == "/inbox" or url.startswith("/inbox/"):
            return self.inbox(url)
        name = "index.html" if url == "/" else url.removeprefix("/")
        path = self.server.root / name
        mime = PAGES.get(name)
        if name.startswith("media/"):
            mime = MEDIA.get(path.suffix.lower())
        if not mime or any(p in ("", ".", "..") for p in name.split("/")) or "\\" in name or "\0" in name:
            return self.send_error(404)
        try:
            if path.resolve(strict=True) != path or not path.is_file():
                return self.send_error(404)
            stream = path.open("rb")
        except (OSError, RuntimeError):
            return self.send_error(404)
        with stream:
            size = os.fstat(stream.fileno()).st_size
            start, end = 0, size-1
            partial = self.headers.get("Range")
            if partial is not None:
                try:
                    start, end = byte_range(partial, size)
                except ValueError:
                    self.send_response(416)
                    self.send_header("Content-Range", f"bytes */{size}")
                    self.send_header("Content-Length", "0")
                    return self.end_headers()
            self.send_response(206 if partial is not None else 200)
            self.send_header("Content-Type", mime)
            self.send_header("Accept-Ranges", "bytes")
            if partial is not None:
                self.send_header("Content-Range", f"bytes {start}-{end}/{size}")
            remaining = end-start+1
            self.send_header("Content-Length", str(remaining))
            self.end_headers()
            if self.command == "HEAD":
                return
            stream.seek(start)
            try:
                while remaining:
                    chunk = stream.read(min(remaining, 128*1024))
                    if not chunk:
                        break
                    self.wfile.write(chunk)
                    remaining -= len(chunk)
            except (BrokenPipeError, ConnectionResetError):
                pass  # A seek can cancel the previous video request.

    do_HEAD = do_GET


def server(root, notes, port):
    root = root.resolve(strict=True)
    notes = notes.parent.resolve() / notes.name
    if not root.is_dir() or notes.suffix != ".json" or notes.is_relative_to(root):
        raise ValueError("Use a gallery directory and an independent .json notes file")
    notes.parent.mkdir(parents=True, exist_ok=True)
    inbox = notes.with_name("inbox.json")
    if notes.name.lower() == inbox.name:
        raise ValueError("The feedback path must differ from inbox.json")
    feedback(notes)
    read_inbox(inbox)
    http = ThreadingHTTPServer(("127.0.0.1", port), Handler)
    http.root, http.notes, http.inbox, http.lock = root, notes, inbox, Condition()
    return http


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--notes", type=Path, required=True)
    parser.add_argument("--port", type=int, default=18765)
    args = parser.parse_args()
    with server(args.root, args.notes, args.port) as http:
        print(f"http://127.0.0.1:{http.server_port}/", flush=True)
        try:
            http.serve_forever()
        except KeyboardInterrupt:
            pass
