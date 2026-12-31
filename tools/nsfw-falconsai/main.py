"""Mosaic tool: one answer for the whole photo: how much is to be seen (a ready classifier, see model.json).

The same main.py serves every tool of this family (tools/nsfw-*); only model.json differs: the model file,
the picture size and colours it wants, and what each of its classes means in our levels
(none < mild < nude < explicit; a model that only knows "safe or not" says none or nsfw).
Run by ONNX Runtime, on the GPU when there is one. Speaks the tool contract in docs/tool-contract.md.

It gives one finding per photo, of kind "nsfw", with no region:
  score        how sure the model is that the photo is not plain (1 - its "none" share)
  data.level   the level of its likeliest class
  data.label   "level: <level>", for the Label picker in Results
  data.shares  the share of every level, adding up to 1
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
with open(os.path.join(HERE, "model.json"), encoding="utf-8") as f:
    MODEL = json.load(f)
PATH = os.path.join(HERE, "models", MODEL["file"])


def log(text):
    print(text, file=sys.stderr, flush=True)


def load():
    import onnxruntime

    wanted = ["CUDAExecutionProvider", "CPUExecutionProvider"]
    providers = [p for p in wanted if p in onnxruntime.get_available_providers()]
    if "CUDAExecutionProvider" in providers and hasattr(onnxruntime, "preload_dlls"):
        try:
            onnxruntime.preload_dlls()
        except Exception as e:  # noqa: BLE001 - whatever goes wrong here, the CPU still works
            log(f"the CUDA libraries could not be loaded: {e}")
    session = onnxruntime.InferenceSession(PATH, providers=providers)
    used = session.get_providers()[0]
    if "CUDAExecutionProvider" in providers and used != "CUDAExecutionProvider":
        log("WARNING: a GPU build of onnxruntime is installed but the GPU could not be used; running on the CPU")
    log(f"{MODEL['name']} ready on {used}")
    return session


def prepare(cv2, np, image):
    size = MODEL["size"]
    if MODEL["fit"] == "crop":   # the middle square, as the model was trained
        height, width = image.shape[:2]
        side = min(height, width)
        top, left = (height - side) // 2, (width - side) // 2
        image = image[top:top + side, left:left + side]
    image = cv2.cvtColor(cv2.resize(image, (size, size), interpolation=cv2.INTER_CUBIC), cv2.COLOR_BGR2RGB)
    pixels = image.astype(np.float32) / 255.0
    pixels = (pixels - np.array(MODEL["mean"], np.float32)) / np.array(MODEL["std"], np.float32)
    return pixels.transpose(2, 0, 1)[None]


def look(cv2, np, session, path):
    # The worker gives photos upright already; do not let OpenCV turn them a second time.
    image = cv2.imread(path, cv2.IMREAD_COLOR | cv2.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("the picture cannot be opened")
    logits = session.run(None, {session.get_inputs()[0].name: prepare(cv2, np, image)})[0].reshape(-1).astype(np.float64)
    if len(logits) != len(MODEL["classes"]):
        raise ValueError(f"the model gave {len(logits)} numbers, model.json names {len(MODEL['classes'])} classes")
    shares = np.exp(logits - logits.max())
    shares /= shares.sum()
    level = MODEL["classes"][int(shares.argmax())]
    by_level = {name: round(float(share), 4) for name, share in zip(MODEL["classes"], shares)}
    return [{"kind": "nsfw", "score": round(1.0 - by_level["none"], 4),
             "data": {"label": "level: " + level, "level": level, "shares": by_level}}]


def main():
    if not os.path.exists(PATH):
        log("The model file is missing. Run once in this folder:  uv run setup.py")
        sys.exit(2)

    # Libraries print to standard output while loading. Keep the real one for answers only.
    answers = os.fdopen(os.dup(1), "w")
    os.dup2(2, 1)

    import cv2
    import numpy as np

    session = load()
    print(json.dumps({"ready": True}), file=answers, flush=True)

    for line in sys.stdin:
        if not line.strip():
            continue
        request = json.loads(line)
        try:
            answer = {"id": request["id"], "findings": look(cv2, np, session, request["file"])}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": f"{type(e).__name__}: {e}"}
        print(json.dumps(answer), file=answers, flush=True)


if __name__ == "__main__":
    main()
