"""Mosaic tool: one embedding for the whole photo.

The picture half of SigLIP 2 in its large form (SO400M/16, 512 pixels: about four times the model of
tools/siglip and five times the pixels), run by ONNX Runtime, on the GPU when there is one. Slower, and meant to
be the better one: the small one is kept to see how much the size buys.
The embedding says what the photo shows, in a space shared with words in many languages: later it gives
search by words ("beach", "születésnap"), photos that look alike, and sorting by what is on them.
Speaks the tool contract in docs/tool-contract.md.

It gives one finding per photo, of kind "photo", with no region and an embedding of the model
"siglip2-so400m16-512-webli" (1152 numbers, length 1). Our own level model in the Labels place learns from it.
"""
import json
import os
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
MODEL = os.path.join(HERE, "models", "siglip2-so400m16-512-webli-visual.onnx")
SIZE = 512   # the model's own: squashed to a square, bicubic, colours to -1 … 1 (its preprocess_cfg.json)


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
    session = onnxruntime.InferenceSession(MODEL, providers=providers)
    used = session.get_providers()[0]
    if "CUDAExecutionProvider" in providers and used != "CUDAExecutionProvider":
        log("WARNING: a GPU build of onnxruntime is installed but the GPU could not be used; running on the CPU")
    log(f"siglip-so400m ready on {used}")
    return session


def embed(cv2, np, session, path):
    # The worker gives photos upright already; do not let OpenCV turn them a second time.
    image = cv2.imread(path, cv2.IMREAD_COLOR | cv2.IMREAD_IGNORE_ORIENTATION)
    if image is None:
        raise ValueError("the picture cannot be opened")
    image = cv2.cvtColor(cv2.resize(image, (SIZE, SIZE), interpolation=cv2.INTER_CUBIC), cv2.COLOR_BGR2RGB)
    pixels = ((image.astype(np.float32) / 255.0 - 0.5) / 0.5).transpose(2, 0, 1)[None]
    vector = session.run(None, {session.get_inputs()[0].name: pixels})[0].reshape(-1)
    length = float(np.linalg.norm(vector))
    if length <= 0:
        raise ValueError("the model gave an empty embedding")
    return [{"kind": "photo", "data": {},
             "embedding": {"model": "siglip2-so400m16-512-webli", "vector": [round(float(v) / length, 6) for v in vector]}}]


def main():
    if not os.path.exists(MODEL):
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
            answer = {"id": request["id"], "findings": embed(cv2, np, session, request["file"])}
        except Exception as e:  # one bad file must not stop the tool
            answer = {"id": request["id"], "error": f"{type(e).__name__}: {e}"}
        print(json.dumps(answer), file=answers, flush=True)


if __name__ == "__main__":
    main()
