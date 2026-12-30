"""Mosaic tool: plain numbers about a photo. No model, only arithmetic on the pixels (OpenCV, CPU).

It gives one finding per photo, of kind "quality", with no region:
  score            how sharp, 0 … 1 (from data.sharpness; 1 is a crisp photo)
  data.sharpness   variance of the Laplacian of the photo at 1024 pixels: below about 50 is blurred
  data.brightness  mean of the grey photo, 0 (black) … 1 (white)
  data.contrast    spread of the grey values (standard deviation), 0 … about 0.35
  data.dark, data.light   the part of the photo that is nearly black, nearly white
  data.hash        a 64-bit difference hash as 16 hex digits: photos that are nearly the same (a resized
                   copy, a second save) have hashes that differ in a few bits only
  data.label       "blurred", "dark", "washed out" or "fine": a first sorting, to be tuned

Speaks the tool contract in docs/tool-contract.md. Nothing in the app shows these numbers yet beyond the
label in Results: they are kept for later (duplicates, picking the best of a series).
"""
import json
import os
import sys


def log(text):
    print(text, file=sys.stderr, flush=True)


def look(cv2, np, path):
    # The worker gives photos upright already; do not let OpenCV turn them a second time.
    image = cv2.imread(path, cv2.IMREAD_GRAYSCALE | cv2.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("the picture cannot be opened")
    height, width = image.shape[:2]
    scale = 1024 / max(width, height)
    if scale < 1:
        image = cv2.resize(image, (max(1, round(width * scale)), max(1, round(height * scale))), interpolation=cv2.INTER_AREA)
    grey = image.astype(np.float32) / 255.0
    sharpness = float(cv2.Laplacian(image, cv2.CV_64F).var())
    brightness, contrast = float(grey.mean()), float(grey.std())
    dark, light = float((grey < 0.08).mean()), float((grey > 0.95).mean())
    # Difference hash: 9 x 8 grey values, each compared with its right neighbour.
    small = cv2.resize(image, (9, 8), interpolation=cv2.INTER_AREA)
    bits = (small[:, 1:] > small[:, :-1]).flatten()
    hashed = "".join(f"{int(''.join('1' if b else '0' for b in bits[i:i + 4]), 2):x}" for i in range(0, 64, 4))
    label = "blurred" if sharpness < 50 else "dark" if brightness < 0.2 else "washed out" if brightness > 0.8 else "fine"
    return [{
        "kind": "quality",
        "score": round(min(1.0, sharpness / 500.0), 4),
        "data": {"label": label, "sharpness": round(sharpness, 2), "brightness": round(brightness, 4),
                 "contrast": round(contrast, 4), "dark": round(dark, 4), "light": round(light, 4), "hash": hashed},
    }]


def main():
    # Libraries print to standard output while loading. Keep the real one for answers only.
    answers = os.fdopen(os.dup(1), "w")
    os.dup2(2, 1)

    import cv2
    import numpy as np

    log(f"photostats ready, OpenCV {cv2.__version__}")
    print(json.dumps({"ready": True}), file=answers, flush=True)

    for line in sys.stdin:
        if not line.strip():
            continue
        request = json.loads(line)
        try:
            answer = {"id": request["id"], "findings": look(cv2, np, request["file"])}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": f"{type(e).__name__}: {e}"}
        print(json.dumps(answer), file=answers, flush=True)


if __name__ == "__main__":
    main()
