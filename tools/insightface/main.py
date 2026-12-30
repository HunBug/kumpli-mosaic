"""Mosaic tool: finds faces in a photo and gives each a 512-number embedding.

Detector SCRFD-10G and recogniser ArcFace R50 from InsightFace's buffalo_l pack. Uses the GPU when
onnxruntime can (CUDA), else the CPU. Speaks the tool contract in docs/tool-contract.md.

Settings, all optional:
  minScore   drop faces the detector is less sure of than this (default 0.5)
  detSize    side of the square the detector looks at (default 640; larger finds smaller faces, slower)
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MODEL_DIR = os.path.join(HERE, "models", "buffalo_l")


def log(text):
    print(text, file=sys.stderr, flush=True)


def load(det_size):
    import onnxruntime
    from insightface.app import FaceAnalysis

    wanted = ["CUDAExecutionProvider", "CPUExecutionProvider"]
    providers = [p for p in wanted if p in onnxruntime.get_available_providers()]
    if "CUDAExecutionProvider" in providers and hasattr(onnxruntime, "preload_dlls"):
        # The GPU build finds the CUDA and cuDNN libraries that were installed beside it as Python packages.
        try:
            onnxruntime.preload_dlls()
        except Exception as e:  # noqa: BLE001 - whatever goes wrong here, the CPU still works
            log(f"the CUDA libraries could not be loaded: {e}")
    app = FaceAnalysis(name="buffalo_l", root=HERE, allowed_modules=["detection", "recognition", "genderage"], providers=providers)
    app.prepare(ctx_id=0 if "CUDAExecutionProvider" in providers else -1, det_size=(det_size, det_size))
    # onnxruntime falls back to the CPU without failing when the GPU cannot be used. Say what really runs.
    used = app.models["detection"].session.get_providers()[0]
    if "CUDAExecutionProvider" in providers and used != "CUDAExecutionProvider":
        log("WARNING: a GPU build of onnxruntime is installed but the GPU could not be used; running on the CPU")
    log(f"insightface ready on {used}, detector size {det_size}")
    return app


def find_faces(app, path, min_score):
    import cv2

    # The worker gives photos upright already; do not let OpenCV turn them a second time.
    image = cv2.imread(path, cv2.IMREAD_COLOR | cv2.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("the picture cannot be opened")
    height, width = image.shape[:2]
    findings = []
    for face in app.get(image):
        score = float(face.det_score)
        if score < min_score:
            continue
        # Boxes come in pixels and may stick out of the picture; the contract wants fractions inside it.
        x1, y1, x2, y2 = [float(v) for v in face.bbox]
        x1, y1 = max(0.0, x1), max(0.0, y1)
        x2, y2 = min(float(width), x2), min(float(height), y2)
        if x2 <= x1 or y2 <= y1:
            continue
        findings.append({
            "kind": "face",
            "region": {"box": [x1 / width, y1 / height, (x2 - x1) / width, (y2 - y1) / height]},
            "score": round(score, 4),
            # age and sex are the model's guess from the face alone (the small "genderage" model of the pack):
            # rough, often years off, kept as data for later (sorting a person's photos by time).
            "data": {"landmarks": [[round(float(x) / width, 5), round(float(y) / height, 5)] for x, y in face.kps],
                     "age": int(face.age) if face.age is not None else None,
                     "sex": face.sex if face.gender is not None else None},
            "embedding": {"model": "arcface-w600k-r50", "vector": [round(float(v), 6) for v in face.normed_embedding]},
        })
    return findings


def main():
    if not os.path.exists(os.path.join(MODEL_DIR, "det_10g.onnx")):
        log("The model files are missing. Run once in this folder:  uv run setup.py")
        sys.exit(2)

    # Libraries print to standard output while loading. Keep the real one for answers only.
    answers = os.fdopen(os.dup(1), "w")
    os.dup2(2, 1)

    det_size = 640
    app = load(det_size)
    print(json.dumps({"ready": True}), file=answers, flush=True)

    for line in sys.stdin:
        if not line.strip():
            continue
        request = json.loads(line)
        settings = request.get("settings") or {}
        try:
            wanted_size = int(settings.get("detSize", 640))
            if wanted_size != det_size:
                det_size = wanted_size
                app.prepare(ctx_id=0, det_size=(det_size, det_size))
            answer = {"id": request["id"], "findings": find_faces(app, request["file"], float(settings.get("minScore", 0.5)))}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": f"{type(e).__name__}: {e}"}
        print(json.dumps(answer), file=answers, flush=True)


if __name__ == "__main__":
    main()
