"""Fetches the model file for this tool (named in model.json). Run once per machine:  uv run setup.py

A fixed revision is fetched and the file is checked against the hash it had when this tool was written.
"""
import hashlib
import json
import os
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(HERE, "model.json"), encoding="utf-8") as f:
    MODEL = json.load(f)


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


if __name__ == "__main__":
    folder = os.path.join(HERE, "models")
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, MODEL["file"])
    if not (os.path.exists(path) and sha256(path) == MODEL["sha256"]):
        print("Fetching", MODEL["file"], f"(about {MODEL['megabytes']} MB)")
        urllib.request.urlretrieve(MODEL["url"], path + ".part")
        got = sha256(path + ".part")
        if got != MODEL["sha256"]:
            os.remove(path + ".part")
            raise SystemExit(f"{MODEL['file']}: the file is not the one this tool was written for (sha256 {got}).")
        os.replace(path + ".part", path)
    print("Model file is in", folder)
