"""Fetches the model file for this tool. Run once per machine:  uv run setup.py

Source: huggingface.co/immich-app/ViT-B-16-SigLIP2__webli, the picture half of Google's SigLIP 2
(ViT-B/16, 224 pixels), exported to ONNX by the Immich project. Licence: Apache-2.0.
A fixed revision is fetched and the file is checked against the hash it had when this tool was written.
The half that reads words (for search) is in the same place under textual/ and is not fetched yet.
"""
import hashlib
import os
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
REVISION = "5f3fc29104ebcf51e9d893af57604badd51a3ea6"
URL = f"https://huggingface.co/immich-app/ViT-B-16-SigLIP2__webli/resolve/{REVISION}/visual/model.onnx"
NAME = "siglip2-b16-webli-visual.onnx"
WANTED = "fee10c729875dd203d94f396ac3d664e301d39c977ef6d92e7f467a2a716f0b0"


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
        print("Fetching", NAME, "(about 370 MB)")
        urllib.request.urlretrieve(URL, path + ".part")
        got = sha256(path + ".part")
        if got != WANTED:
            os.remove(path + ".part")
            raise SystemExit(f"{NAME}: the file is not the one this tool was written for (sha256 {got}).")
        os.replace(path + ".part", path)
    print("Model file is in", folder)
