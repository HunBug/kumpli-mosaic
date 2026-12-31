"""Fetches the detector for this tool. Run once per machine:  uv run setup.py

Source: huggingface.co/opencv/object_detection_yolox, YOLOX-S trained on COCO, from the OpenCV model zoo.
Licence: Apache-2.0. A fixed revision, checked against the hash the file had when this tool was written.
The model that makes the embeddings is the one of tools/siglip, read from that tool's folder.
"""
import hashlib
import os
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
REVISION = "78c368f74ce73ee28fc7a1be418a598c71b58b52"
URL = f"https://huggingface.co/opencv/object_detection_yolox/resolve/{REVISION}/object_detection_yolox_2022nov.onnx"
NAME = "object_detection_yolox_2022nov.onnx"
WANTED = "c5c2d13e59ae883e6af3b45daea64af4833a4951c92d116ec270d9ddbe998063"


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
        print("Fetching", NAME, "(about 36 MB)")
        urllib.request.urlretrieve(URL, path + ".part")
        got = sha256(path + ".part")
        if got != WANTED:
            os.remove(path + ".part")
            raise SystemExit(f"{NAME}: the file is not the one this tool was written for (sha256 {got}).")
        os.replace(path + ".part", path)
    print("Model file is in", folder)
