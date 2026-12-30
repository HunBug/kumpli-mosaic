"""Mosaic tool: finds faces in a photo and gives each a 128-number embedding.

Detector YuNet and recogniser SFace from the OpenCV model zoo, run by OpenCV itself on the CPU.
A different family from InsightFace (tools/insightface), so the two can be held against each other.
Speaks the tool contract in docs/tool-contract.md.

YuNet sees faces well only within a range of sizes in the picture it is given: very large faces are
missed in a large picture, very small ones in a small picture. So the photo is looked at in several
sizes and the answers are merged.

Settings, all optional:
  minScore   drop faces the detector is less sure of than this (default 0.6)
  sizes      longest sides, in pixels, at which the photo is looked at (default [640, 1600])
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DETECTOR = os.path.join(HERE, "models", "face_detection_yunet_2023mar.onnx")
RECOGNISER = os.path.join(HERE, "models", "face_recognition_sface_2021dec.onnx")
SAME_FACE = 0.4   # two answers from different sizes are one face when their boxes overlap this much


def log(text):
    print(text, file=sys.stderr, flush=True)


def overlap(a, b):
    """Intersection over union of two boxes given as x, y, width, height."""
    width = min(a[0] + a[2], b[0] + b[2]) - max(a[0], b[0])
    height = min(a[1] + a[3], b[1] + b[3]) - max(a[1], b[1])
    if width <= 0 or height <= 0:
        return 0.0
    shared = width * height
    return shared / (a[2] * a[3] + b[2] * b[3] - shared)


def detect(cv2, image, sizes, min_score):
    """Rows of YuNet (box, five landmarks, score) in the pixels of the full picture, best first, each face once."""
    height, width = image.shape[:2]
    rows = []
    for size in sorted({int(s) for s in sizes}):
        scale = min(1.0, size / max(width, height))
        seen = image if scale == 1.0 else cv2.resize(
            image, (max(1, round(width * scale)), max(1, round(height * scale))), interpolation=cv2.INTER_AREA)
        detector = cv2.FaceDetectorYN.create(DETECTOR, "", (seen.shape[1], seen.shape[0]), min_score, 0.3, 5000)
        _, found = detector.detect(seen)
        for row in found if found is not None else []:
            row = row.copy()
            row[:14] /= scale
            rows.append(row)
        if scale == 1.0:
            break   # larger sizes would show the same picture again
    rows.sort(key=lambda r: -float(r[14]))
    kept = []
    for row in rows:
        if all(overlap(row[:4], other[:4]) < SAME_FACE for other in kept):
            kept.append(row)
    return kept


def find_faces(cv2, np, recogniser, path, sizes, min_score):
    # The worker gives photos upright already; do not let OpenCV turn them a second time.
    image = cv2.imread(path, cv2.IMREAD_COLOR | cv2.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("the picture cannot be opened")
    height, width = image.shape[:2]
    findings = []
    for row in detect(cv2, image, sizes, min_score):
        # Boxes come in pixels and may stick out of the picture; the contract wants fractions inside it.
        x1, y1 = max(0.0, float(row[0])), max(0.0, float(row[1]))
        x2, y2 = min(float(width), float(row[0] + row[2])), min(float(height), float(row[1] + row[3]))
        if x2 <= x1 or y2 <= y1:
            continue
        vector = recogniser.feature(recogniser.alignCrop(image, row)).flatten()
        length = float(np.linalg.norm(vector))
        finding = {
            "kind": "face",
            "region": {"box": [x1 / width, y1 / height, (x2 - x1) / width, (y2 - y1) / height]},
            "score": round(min(1.0, float(row[14])), 4),
            # YuNet's order: right eye, left eye, nose, right and left corner of the mouth (the person's own right and left).
            "data": {"landmarks": [[round(float(row[4 + 2 * i]) / width, 5), round(float(row[5 + 2 * i]) / height, 5)] for i in range(5)]},
        }
        if length > 0:
            finding["embedding"] = {"model": "sface-2021dec", "vector": [round(float(v) / length, 6) for v in vector]}
        findings.append(finding)
    return findings


def main():
    if not (os.path.exists(DETECTOR) and os.path.exists(RECOGNISER)):
        log("The model files are missing. Run once in this folder:  uv run setup.py")
        sys.exit(2)

    # Libraries print to standard output while loading. Keep the real one for answers only.
    answers = os.fdopen(os.dup(1), "w")
    os.dup2(2, 1)

    import cv2
    import numpy as np

    recogniser = cv2.FaceRecognizerSF.create(RECOGNISER, "")
    log(f"yunet ready on the CPU, OpenCV {cv2.__version__}")
    print(json.dumps({"ready": True}), file=answers, flush=True)

    for line in sys.stdin:
        if not line.strip():
            continue
        request = json.loads(line)
        settings = request.get("settings") or {}
        try:
            sizes = settings.get("sizes") or [640, 1600]
            if not isinstance(sizes, list) or not all(isinstance(s, (int, float)) and 64 <= s <= 4096 for s in sizes):
                raise ValueError("sizes must be a list of numbers between 64 and 4096")
            answer = {"id": request["id"], "findings": find_faces(
                cv2, np, recogniser, request["file"], sizes, float(settings.get("minScore", 0.6)))}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": f"{type(e).__name__}: {e}"}
        print(json.dumps(answer), file=answers, flush=True)


if __name__ == "__main__":
    main()
