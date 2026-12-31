"""Mosaic tool: what of a body is seen in a photo, as labelled boxes, and one level for the whole photo.

The model is NudeNet's bigger detector (640m: a medium YOLO looking at 640 pixels, about 100 MB; AGPL-3.0),
fetched by setup.py and run through the `nudenet` package by ONNX Runtime on the CPU. The same labels as the
small one in tools/nudenet, to be compared with it. It knows 18 things: breast, buttocks, genitalia, anus, belly, armpits and
feet, each "covered" or "exposed" where that makes sense, and female / male faces.
Speaks the tool contract in docs/tool-contract.md.

It gives two kinds of finding:
  body   one per thing seen: a box, a score, and data.label (plain words), data.code (the model's name),
         data.part, data.state ("exposed" / "covered"), data.level
  nsfw   one for the whole photo: data.level, the highest level among its boxes, and data.labels

The levels are ours, not the model's (see LEVELS): none < mild < nude < explicit.
Faces are left to the face tools and not reported.

Settings, all optional:
  minScore   drop what the model is less sure of than this (default 0.3)
"""
import json
import os
import sys

MODEL = os.path.join(os.path.dirname(os.path.abspath(__file__)), "models", "nudenet-640m.onnx")

# What each of the model's names means for us: (part, state, level).
LEVELS = {
    "FEMALE_GENITALIA_EXPOSED": ("female genitalia", "exposed", "explicit"),
    "MALE_GENITALIA_EXPOSED": ("male genitalia", "exposed", "explicit"),
    "ANUS_EXPOSED": ("anus", "exposed", "explicit"),
    "FEMALE_BREAST_EXPOSED": ("female breast", "exposed", "nude"),
    "BUTTOCKS_EXPOSED": ("buttocks", "exposed", "nude"),
    "FEMALE_GENITALIA_COVERED": ("female genitalia", "covered", "mild"),
    "FEMALE_BREAST_COVERED": ("female breast", "covered", "mild"),
    "BUTTOCKS_COVERED": ("buttocks", "covered", "mild"),
    "ANUS_COVERED": ("anus", "covered", "mild"),
    "MALE_BREAST_EXPOSED": ("male breast", "exposed", "mild"),
    "BELLY_EXPOSED": ("belly", "exposed", "mild"),
    "BELLY_COVERED": ("belly", "covered", "none"),
    "ARMPITS_EXPOSED": ("armpits", "exposed", "none"),
    "ARMPITS_COVERED": ("armpits", "covered", "none"),
    "FEET_EXPOSED": ("feet", "exposed", "none"),
    "FEET_COVERED": ("feet", "covered", "none"),
}
ORDER = ["none", "mild", "nude", "explicit"]


def log(text):
    print(text, file=sys.stderr, flush=True)


def look(cv2, detector, path, min_score):
    # The worker gives photos upright already; do not let OpenCV turn them a second time.
    image = cv2.imread(path, cv2.IMREAD_COLOR | cv2.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("the picture cannot be opened")
    height, width = image.shape[:2]
    findings = []
    for found in detector.detect(image):
        code, score = found["class"], float(found["score"])
        if code not in LEVELS or score < min_score:
            continue   # a face, or too unsure
        part, state, level = LEVELS[code]
        # Boxes come in pixels and may stick out of the picture; the contract wants fractions inside it.
        x, y, w, h = (float(v) for v in found["box"])
        x1, y1, x2, y2 = max(0.0, x), max(0.0, y), min(float(width), x + w), min(float(height), y + h)
        if x2 <= x1 or y2 <= y1:
            continue
        findings.append({
            "kind": "body",
            "region": {"box": [x1 / width, y1 / height, (x2 - x1) / width, (y2 - y1) / height]},
            "score": round(min(1.0, score), 4),
            "data": {"label": f"{part}, {state}", "code": code, "part": part, "state": state, "level": level},
        })
    # One finding for the whole photo: the highest level seen, and how sure the model was of it.
    level = max((f["data"]["level"] for f in findings), key=ORDER.index, default="none")
    top = [f for f in findings if f["data"]["level"] == level]
    findings.append({
        "kind": "nsfw",
        "score": max((f["score"] for f in top), default=0.0) if level != "none" else 0.0,
        "data": {"label": "level: " + level, "level": level,
                 "labels": sorted({f["data"]["label"] for f in findings})},
    })
    return findings


def main():
    if not os.path.exists(MODEL):
        log("The model file is missing. Run once in this folder:  uv run setup.py")
        sys.exit(2)

    # Libraries print to standard output while loading. Keep the real one for answers only.
    answers = os.fdopen(os.dup(1), "w")
    os.dup2(2, 1)

    import cv2
    from nudenet import NudeDetector

    detector = NudeDetector(model_path=MODEL, inference_resolution=640)
    log(f"nudenet-640m ready on the CPU, OpenCV {cv2.__version__}")
    print(json.dumps({"ready": True}), file=answers, flush=True)

    for line in sys.stdin:
        if not line.strip():
            continue
        request = json.loads(line)
        settings = request.get("settings") or {}
        try:
            answer = {"id": request["id"], "findings": look(
                cv2, detector, request["file"], float(settings.get("minScore", 0.3)))}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": f"{type(e).__name__}: {e}"}
        print(json.dumps(answer), file=answers, flush=True)


if __name__ == "__main__":
    main()
