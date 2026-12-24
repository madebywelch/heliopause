"""Publish and follow decisions on a running local Heliosphere dashboard."""
import argparse
import base64
from http.client import HTTPConnection, HTTPException
import json
from pathlib import Path
import re
import time


def publish(path, revision):
    question = json.loads(path.read_bytes())
    if not isinstance(question, dict) or not isinstance(question.get("options"), list):
        raise ValueError("Expected a JSON question with an options array")
    if "revision" in question or "uploads" in question:
        raise ValueError("Use --revision to replace a published question")
    if revision is not None:
        question["revision"] = revision
    folder = path.resolve().parent
    uploads = {}
    total = 0
    for option in question["options"]:
        if (not isinstance(option, dict) or not isinstance(option.get("id"), str)
                or not isinstance(option.get("image", ""), str)):
            raise ValueError("Expected an option object with an optional image filename")
        name = option.get("image")
        if not name or name.startswith("media/"):
            continue
        image = folder / name
        if (Path(name).is_absolute() or ".." in Path(name).parts or image.resolve() != image
                or not image.is_file() or image.suffix.lower() not in (".png", ".jpg", ".webp")):
            raise ValueError("Images must be PNG, JPG or WebP files under the question directory")
        total += image.stat().st_size
        if total > 23 * 1024 * 1024:
            raise ValueError("Upload exceeds 23 MiB. Use existing media/ paths for larger images.")
        uploads[option["id"]] = base64.b64encode(image.read_bytes()).decode("ascii")
        option["image"] = "media/" + image.name
    question["uploads"] = uploads
    return question


def request(port, route, data=None, etag=None):
    headers = {"X-Heliosphere-CLI": "1"}
    if etag:
        headers["If-None-Match"] = etag
    body = None
    if data is not None:
        headers["Content-Type"] = "application/json"
        body = json.dumps(data, allow_nan=False).encode()
    conn = HTTPConnection("127.0.0.1", port, timeout=15)
    try:
        conn.request("POST" if data is not None else "GET", route, body, headers)
        response = conn.getresponse()
        raw = response.read()
        if response.status == 304:
            return None, etag
        if response.headers.get_content_type() != "application/json":
            raise ValueError(f"Server returned {response.status} {response.reason}")
        result = json.loads(raw)
        if response.status != 200:
            raise ValueError(f'{response.status}: {result.get("error", response.reason)}')
        return result, response.getheader("ETag")
    finally:
        conn.close()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=18765, help="loopback HTTP port (default 18765)")
    commands = parser.add_subparsers(dest="command", required=True)
    add = commands.add_parser("publish", help="add a question or replace its expected revision")
    add.add_argument("file", type=Path, help="question JSON. Use media/ for gallery images or relative filenames for uploads")
    add.add_argument("--revision", type=int, help="replace this revision and reset the answer")
    commands.add_parser("list", help="show all open questions and answers")
    commands.add_parser("feedback", help="read Flora replies, pins and optional notes")
    commands.add_parser("inspect", help="include closed questions by ID").add_argument("id")
    close = commands.add_parser("close", aliases=["withdraw"], help="remove from the dashboard but retain the answer")
    close.add_argument("id")
    close.add_argument("--revision", type=int, required=True)
    watch = commands.add_parser("watch", help="print a JSON line on change. Ctrl+C stops watching")
    watch.add_argument("id", nargs="?")
    args = parser.parse_args()
    if not 1 <= args.port <= 65535:
        parser.error("Port must be between 1 and 65535")
    ident = getattr(args, "id", None)
    if ident is not None and not re.fullmatch(r"[a-zA-Z0-9][a-zA-Z0-9_-]{0,127}", ident):
        parser.error("Invalid question ID")

    try:
        if args.command == "publish":
            result, _ = request(args.port, "/publish", publish(args.file, args.revision))
        elif args.command == "feedback":
            result, _ = request(args.port, "/feedback")
        elif args.command in ("close", "withdraw"):
            result, _ = request(args.port, "/close", {"id": ident, "revision": args.revision})
        else:
            route = "/inbox" + ("/" + ident if ident else "")
            etag = previous = None
            while True:
                result, etag = request(args.port, route, etag=etag)
                if args.command != "watch":
                    break
                if result is not None and result != previous:
                    print(json.dumps(result, separators=(",", ":")), flush=True)
                    previous = result
                time.sleep(1)
        print(json.dumps(result, indent=2))
    except KeyboardInterrupt:
        pass
    except (OSError, ValueError, RuntimeError, HTTPException) as error:
        parser.exit(1, f"Heliosphere: {error}\n")


if __name__ == "__main__":
    main()
