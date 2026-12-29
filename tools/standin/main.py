"""A stand-in tool: it finds nothing real. It exists to try the path from a run to stored findings
without a model, and to show the shape of a tool. Standard library only.

The contract (see docs/tool-contract.md): print one JSON line {"ready": true} when ready; then read one
JSON request per line from standard input and print one JSON answer per line to standard output.
Everything else a tool wants to say goes to standard error.

Settings, all optional:
  boxes    how many boxes to invent per picture (default 1)
  sleepMs  wait this long per picture
  failOn   answer with an error when the file name contains this text
  crashOn  die when the file name contains this text
  badBox   return a box outside the picture
  embed    give each box a made-up embedding of four numbers
"""
import hashlib
import json
import os
import sys
import time


def invent_boxes(path, count):
    digest = hashlib.sha256(os.path.basename(path).encode()).digest()
    boxes = []
    for i in range(count):
        x = digest[i * 4 % 32] / 255 * 0.6
        y = digest[(i * 4 + 1) % 32] / 255 * 0.6
        w = 0.1 + digest[(i * 4 + 2) % 32] / 255 * 0.3
        h = 0.1 + digest[(i * 4 + 3) % 32] / 255 * 0.3
        boxes.append({"kind": "box", "region": {"box": [x, y, w, h]},
                      "score": round(digest[(i + 16) % 32] / 255, 3), "data": {"index": i}})
    return boxes


def main():
    print(json.dumps({"ready": True}), flush=True)
    for line in sys.stdin:
        if not line.strip():
            continue
        request = json.loads(line)
        settings = request.get("settings") or {}
        name = os.path.basename(request["file"])
        try:
            if settings.get("crashOn") and settings["crashOn"] in name:
                print("standin: asked to crash on " + name, file=sys.stderr, flush=True)
                os._exit(3)
            if settings.get("sleepMs"):
                time.sleep(settings["sleepMs"] / 1000)
            if settings.get("failOn") and settings["failOn"] in name:
                raise ValueError("asked to fail on this file")
            with open(request["file"], "rb") as f:
                if not f.read(1):
                    raise ValueError("the file is empty")
            findings = invent_boxes(request["file"], int(settings.get("boxes", 1)))
            if settings.get("embed"):
                for finding in findings:
                    box = finding["region"]["box"]
                    finding["embedding"] = {"model": "standin-4", "vector": box}
            if settings.get("badBox"):
                findings[0]["region"]["box"] = [0.9, 0.9, 0.5, 0.5]
            answer = {"id": request["id"], "findings": findings}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": str(e)}
        print(json.dumps(answer), flush=True)


if __name__ == "__main__":
    main()
