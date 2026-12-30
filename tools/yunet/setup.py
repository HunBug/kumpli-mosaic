"""Fetches the model files for this tool. Run once per machine, by hand:  uv run setup.py

Source: the OpenCV model zoo (github.com/opencv/opencv_zoo).
  YuNet face detector, version 2023mar: MIT licence.
  SFace face recogniser, version 2021dec: Apache 2.0 licence.
Each file is checked against the hash it had when this tool was written.
"""
import hashlib
import os
import urllib.request

HERE = os.path.dirname(os.path.abspath(__file__))
ZOO = "https://github.com/opencv/opencv_zoo/raw/main/models/"
FILES = {
    "face_detection_yunet_2023mar.onnx":
        ("face_detection_yunet/", "8f2383e4dd3cfbb4553ea8718107fc0423210dc964f9f4280604804ed2552fa4"),
    "face_recognition_sface_2021dec.onnx":
        ("face_recognition_sface/", "0ba9fbfa01b5270c96627c4ef784da859931e02f04419c829e83484087c34e79"),
}


def sha256(path):
    digest = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            digest.update(block)
    return digest.hexdigest()


if __name__ == "__main__":
    folder = os.path.join(HERE, "models")
    os.makedirs(folder, exist_ok=True)
    for name, (where, wanted) in FILES.items():
        path = os.path.join(folder, name)
        if not (os.path.exists(path) and sha256(path) == wanted):
            print("Fetching", name)
            urllib.request.urlretrieve(ZOO + where + name, path + ".part")
            got = sha256(path + ".part")
            if got != wanted:
                os.remove(path + ".part")
                raise SystemExit(f"{name}: the file is not the one this tool was written for (sha256 {got}).")
            os.replace(path + ".part", path)
    print("Model files are in", folder)
