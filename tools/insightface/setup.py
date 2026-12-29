"""Fetches the model files for this tool. Run once per machine, by hand:  uv run setup.py

Source: the buffalo_l pack of the InsightFace project (github.com/deepinsight/insightface, release v0.7).
Licence of the model files: non-commercial research use only. That fits a private family archive;
it would not fit anything sold or published. The code of InsightFace is MIT.
"""
import os

from insightface.app import FaceAnalysis

HERE = os.path.dirname(os.path.abspath(__file__))

if __name__ == "__main__":
    # FaceAnalysis downloads the pack into <root>/models/buffalo_l when it is not there.
    FaceAnalysis(name="buffalo_l", root=HERE, allowed_modules=["detection", "recognition"],
                 providers=["CPUExecutionProvider"])
    print("Model files are in", os.path.join(HERE, "models", "buffalo_l"))
