"""Fetches the model file for this tool. Run once per machine:  uv run setup.py

The file is NudeNet's 640m.onnx (release v3.4-weights of github.com/notAI-tech/NudeNet, AGPL-3.0). GitHub hands
that release out only to logged-in users, so a copy on Hugging Face is fetched: the same size as the release
file, and the same hash in two copies kept by different people. A fixed revision, checked against that hash.
The matching 640m.pt (for training on our own corrected boxes, later) is in the same place.
"""
import hashlib
import os
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
URL = "https://huggingface.co/SimonJoz/nudenet/resolve/2b20805bd4ab2a9edbbb99fa862f68411c00286a/640m.onnx"
NAME = "nudenet-640m.onnx"
WANTED = "04fe3d77980780c1f8297dc6d7f942fd5b3abe6942a188f742a85241e4f634eb"


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


if __name__ == "__main__":
    folder = os.path.join(HERE, "models")
    os.makedirs(folder, exist_ok=True)
    path = os.path.join(folder, NAME)
    if not (os.path.exists(path) and sha256(path) == WANTED):
        print("Fetching", NAME, "(about 100 MB)")
        urllib.request.urlretrieve(URL, path + ".part")
        got = sha256(path + ".part")
        if got != WANTED:
            os.remove(path + ".part")
            raise SystemExit(f"{NAME}: the file is not the one this tool was written for (sha256 {got}).")
        os.replace(path + ".part", path)
    print("Model file is in", folder)
