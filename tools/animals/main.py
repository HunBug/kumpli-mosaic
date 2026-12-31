"""Mosaic tool: the animals in a photo, as labelled boxes, each with an embedding of what is in the box.

The face tools know human faces only; a cat or a dog needs its own path. Two models, run by ONNX Runtime,
on the GPU when there is one:
  - YOLOX-S (OpenCV model zoo, trained on COCO, Apache-2.0) finds things; only its animals are kept:
    bird, cat, dog, horse, sheep, cow, elephant, bear, zebra, giraffe.
  - SigLIP 2 (the model file of tools/siglip) turns each box into an embedding, to tell one cat from another
    later: grouping and naming as for faces. Without that file the boxes are given without embeddings.
Speaks the tool contract in docs/tool-contract.md.

It gives findings of kind "animal": a box around the whole animal (not its face), a score, data.label
("cat"), and an embedding of the model "siglip2-b16-webli" (768 numbers, length 1) made of the box with a
little room around it.

Settings, all optional:
  minScore   drop what the detector is less sure of than this (default 0.4)
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DETECTOR = os.path.join(HERE, "models", "object_detection_yolox_2022nov.onnx")
EMBEDDER = os.path.join(HERE, "..", "siglip", "models", "siglip2-b16-webli-visual.onnx")
ANIMALS = {14: "bird", 15: "cat", 16: "dog", 17: "horse", 18: "sheep", 19: "cow", 20: "elephant", 21: "bear", 22: "zebra", 23: "giraffe"}
SIZE = 640          # the detector's picture: fitted in from the top left corner, the rest grey
STRIDES = (8, 16, 32)
CROP = 224          # the embedder's picture
ROOM = 0.08         # this much of the box is added on every side before it is embedded


def log(text):
    print(text, file=sys.stderr, flush=True)


def session(onnxruntime, path, name):
    wanted = ["CUDAExecutionProvider", "CPUExecutionProvider"]
    providers = [p for p in wanted if p in onnxruntime.get_available_providers()]
    made = onnxruntime.InferenceSession(path, providers=providers)
    used = made.get_providers()[0]
    if "CUDAExecutionProvider" in providers and used != "CUDAExecutionProvider":
        log("WARNING: a GPU build of onnxruntime is installed but the GPU could not be used; running on the CPU")
    log(f"animals: {name} ready on {used}")
    return made


def grids(np):
    points, strides = [], []
    for stride in STRIDES:
        side = SIZE // stride
        xv, yv = np.meshgrid(np.arange(side), np.arange(side))
        points.append(np.stack((xv, yv), 2).reshape(-1, 2))
        strides.append(np.full((side * side, 1), stride))
    return np.concatenate(points).astype(np.float32), np.concatenate(strides).astype(np.float32)


def detect(cv2, np, detector, grid, image, min_score):
    """The animals of the picture as (x1, y1, x2, y2 in pixels, score, label), the surest first."""
    height, width = image.shape[:2]
    ratio = min(SIZE / height, SIZE / width)
    padded = np.full((SIZE, SIZE, 3), 114.0, np.float32)
    small = cv2.resize(cv2.cvtColor(image, cv2.COLOR_BGR2RGB), (int(width * ratio), int(height * ratio)), interpolation=cv2.INTER_LINEAR)
    padded[:small.shape[0], :small.shape[1]] = small
    out = detector.run(None, {detector.get_inputs()[0].name: padded.transpose(2, 0, 1)[None]})[0][0]
    points, strides = grid
    centre = (out[:, :2] + points) * strides
    size = np.exp(out[:, 2:4]) * strides
    scores = out[:, 4:5] * out[:, 5:]
    wanted = sorted(ANIMALS)
    best = scores[:, wanted].argmax(axis=1)
    score = scores[:, wanted].max(axis=1)
    keep = score >= min_score
    if not keep.any():
        return []
    centre, size, score, best = centre[keep], size[keep], score[keep], best[keep]
    boxes = np.concatenate([centre - size / 2, size], axis=1) / ratio          # x, y, w, h in the photo's pixels
    # One animal is one box, whatever the detector calls it: the surest name wins.
    chosen = cv2.dnn.NMSBoxes(boxes.tolist(), score.tolist(), min_score, 0.5)
    found = []
    for i in np.array(chosen).reshape(-1):
        x, y, w, h = boxes[i]
        x1, y1, x2, y2 = max(0.0, float(x)), max(0.0, float(y)), min(float(width), float(x + w)), min(float(height), float(y + h))
        if x2 - x1 >= 2 and y2 - y1 >= 2:
            found.append((x1, y1, x2, y2, float(score[i]), ANIMALS[wanted[int(best[i])]]))
    return sorted(found, key=lambda one: -one[4])


def embed(cv2, np, embedder, image, box):
    height, width = image.shape[:2]
    x1, y1, x2, y2 = box
    dx, dy = (x2 - x1) * ROOM, (y2 - y1) * ROOM
    crop = image[int(max(0, y1 - dy)):int(min(height, y2 + dy)) + 1, int(max(0, x1 - dx)):int(min(width, x2 + dx)) + 1]
    crop = cv2.cvtColor(cv2.resize(crop, (CROP, CROP), interpolation=cv2.INTER_CUBIC), cv2.COLOR_BGR2RGB)
    pixels = ((crop.astype(np.float32) / 255.0 - 0.5) / 0.5).transpose(2, 0, 1)[None]
    vector = embedder.run(None, {embedder.get_inputs()[0].name: pixels})[0].reshape(-1)
    length = float(np.linalg.norm(vector))
    return None if length <= 0 else [round(float(v) / length, 6) for v in vector]


def look(cv2, np, detector, embedder, grid, path, min_score):
    # The worker gives photos upright already; do not let OpenCV turn them a second time.
    image = cv2.imread(path, cv2.IMREAD_COLOR | cv2.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("the picture cannot be opened")
    height, width = image.shape[:2]
    findings = []
    for x1, y1, x2, y2, score, label in detect(cv2, np, detector, grid, image, min_score):
        finding = {"kind": "animal", "region": {"box": [x1 / width, y1 / height, (x2 - x1) / width, (y2 - y1) / height]},
                   "score": round(min(1.0, score), 4), "data": {"label": label}}
        vector = embed(cv2, np, embedder, image, (x1, y1, x2, y2)) if embedder is not None else None
        if vector is not None:
            finding["embedding"] = {"model": "siglip2-b16-webli", "vector": vector}
        findings.append(finding)
    return findings


def main():
    if not os.path.exists(DETECTOR):
        log("The model file is missing. Run once in this folder:  uv run setup.py")
        sys.exit(2)

    # Libraries print to standard output while loading. Keep the real one for answers only.
    answers = os.fdopen(os.dup(1), "w")
    os.dup2(2, 1)

    import cv2
    import numpy as np
    import onnxruntime

    if "CUDAExecutionProvider" in onnxruntime.get_available_providers() and hasattr(onnxruntime, "preload_dlls"):
        try:
            onnxruntime.preload_dlls()
        except Exception as e:  # noqa: BLE001 - whatever goes wrong here, the CPU still works
            log(f"the CUDA libraries could not be loaded: {e}")
    detector = session(onnxruntime, DETECTOR, "the detector")
    embedder = None
    if os.path.exists(EMBEDDER):
        embedder = session(onnxruntime, EMBEDDER, "the embedder")
    else:
        log("WARNING: the model file of tools/siglip is not there (run its setup.py): boxes are given without embeddings")
    grid = grids(np)
    print(json.dumps({"ready": True}), file=answers, flush=True)

    for line in sys.stdin:
        if not line.strip():
            continue
        request = json.loads(line)
        settings = request.get("settings") or {}
        try:
            answer = {"id": request["id"], "findings": look(
                cv2, np, detector, embedder, grid, request["file"], float(settings.get("minScore", 0.4)))}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": f"{type(e).__name__}: {e}"}
        print(json.dumps(answer), file=answers, flush=True)


if __name__ == "__main__":
    main()
