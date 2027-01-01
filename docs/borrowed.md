# Borrowed parts

Every library, model, engine and UI component Mosaic uses, written down when it is added (`coding.md`, rule 6.3).
Code and model weights often have different licences; note both.

| Part | Version | Used for | Where | Licence (code / model) | Source of the model file |
|---|---|---|---|---|---|
| .NET, ASP.NET Core | 11 | All C# programs | everywhere | MIT | - |
| PostgreSQL | 18 | The one database | server | PostgreSQL License | - |
| pgvector (`pgvector/pgvector:pg18` image) | 0.8.x | Vectors; the image is used already, the extension not yet | server | PostgreSQL License | - |
| Npgsql | 11.0.0 | Postgres driver | server | PostgreSQL License | - |
| Dapper | 2.1.100 | Plain SQL with mapping | server | Apache-2.0 | - |
| DbUp (`dbup-postgresql`) | 7.0.1 | Numbered migrations | server | MIT | - |
| NetVips + system `libvips` | 3.2.0 / 8.19 | Upright JPEGs in three sizes, picture sizes, HEIC | server | MIT / LGPL-2.1 | - |
| MetadataExtractor | 2.9.0 | Dates from EXIF and QuickTime | server | Apache-2.0 | - |
| Avalonia | 12.2.2 | Desktop UI | desktop | MIT | - |
| CommunityToolkit.Mvvm | 8.4.2 | View models | desktop | MIT | - |
| xunit v3, Avalonia.Headless.XUnit, Testcontainers, Mvc.Testing | 3.2.2 / 12.2.2 / 4.17.0 / 11.0.1 | Tests | tests | Apache-2.0 / MIT / MIT / MIT | - |
| Three paintings in `tests/fixtures/archive/faces` | - | Faces for tests | tests | public domain | Wikimedia Commons, see `tests/fixtures/README.md` |

Not used, on purpose: `NetVips.Native` (its bundled libvips cannot read the HEIC that phones write; the system
libvips can), `exiftool` (MetadataExtractor reads what we need in-process; exiftool stays an option for odd files).

## Tools

| Part | Version | Used for | Where | Licence (code / model) | Source of the model file |
|---|---|---|---|---|---|
| InsightFace | 0.7.3 | Face detection and embeddings | `tools/insightface` | MIT / **model files: non-commercial research use only** | pack `buffalo_l` (detector `det_10g.onnx` = SCRFD-10G, recogniser `w600k_r50.onnx` = ArcFace R50 on WebFace600K), fetched by `uv run setup.py` from the InsightFace GitHub release v0.7 |
| onnxruntime / onnxruntime-gpu | locked in `uv.lock` | Runs the models: the CPU build on the laptop, the GPU build on neolinux | `tools/insightface` | MIT | - |
| NVIDIA CUDA and cuDNN runtime (`nvidia-*` Python packages) | locked in `uv.lock` | Needed by onnxruntime-gpu, only on a machine with a GPU | `tools/insightface` | NVIDIA's own licence: free to use, not open source | - |
| opencv-python-headless, numpy | locked in `uv.lock` | Reading pictures | `tools/insightface` | Apache-2.0 / BSD-3 | - |
| YuNet face detector | 2023mar | Face detection, the second family | `tools/yunet` | MIT / MIT | OpenCV model zoo (github.com/opencv/opencv_zoo), `face_detection_yunet_2023mar.onnx`, fetched and hash-checked by `uv run setup.py` into `tools/yunet/models/` |
| SFace face recogniser | 2021dec | Embeddings (128 numbers) for YuNet's faces | `tools/yunet` | Apache-2.0 / Apache-2.0 | OpenCV model zoo, `face_recognition_sface_2021dec.onnx`, same step |
| opencv-python-headless, numpy | locked in `uv.lock` | Runs both models (OpenCV's own engine, CPU) | `tools/yunet` | Apache-2.0 / BSD-3 | - |
| SigLIP 2, picture half (ViT-B/16, 224) | revision `5f3fc291` of `immich-app/ViT-B-16-SigLIP2__webli` | One embedding per photo (768 numbers): search by words and similar photos, later | `tools/siglip` | - / Apache-2.0 | Hugging Face, Immich's ONNX export of Google's model; fetched and hash-checked by `uv run setup.py` into `tools/siglip/models/` |
| SigLIP 2, picture half, large (SO400M/16, 512) | revision `29a96153` of `immich-app/ViT-SO400M-16-SigLIP2-512__webli` | One embedding per photo (1152 numbers), the one our own level model is meant to learn from | `tools/siglip-so400m` | - / Apache-2.0 | Hugging Face, `visual/model.onnx` (1.7 GB), fetched and hash-checked by `uv run setup.py` |
| onnxruntime / onnxruntime-gpu, opencv-python-headless, numpy | locked in `uv.lock` | Runs the model, on the GPU when there is one | `tools/siglip` | MIT / Apache-2.0 / BSD-3 | - |
| opencv-python-headless, numpy | locked in `uv.lock` | Sharpness, brightness and a difference hash, no model | `tools/photostats` | Apache-2.0 / BSD-3 | - |
| InsightFace `genderage` model (in `buffalo_l`) | 0.7.3 | A rough age and sex per face, since tool version `-2` | `tools/insightface` | as the pack: **non-commercial research use only** | same pack |
| YOLOX-S object detector (COCO) | revision `78c368f7` of `opencv/object_detection_yolox` (`object_detection_yolox_2022nov.onnx`) | Boxes around animals (cat, dog, bird, horse …); each box gets an embedding from the SigLIP 2 file of `tools/siglip` | `tools/animals` | - / Apache-2.0 | Hugging Face (OpenCV model zoo), fetched and hash-checked by `uv run setup.py` |
| NudeNet detector, the bigger model | 3.4 (`640m.onnx`) | Labels and boxes for what is seen of a body; a medium YOLO looking at 640 pixels. The small model (`320n`) was tried first and removed: too many mistakes | `tools/nudenet-640m` | **AGPL-3.0** / AGPL-3.0 | Hugging Face `SimonJoz/nudenet`, revision `2b20805b` (GitHub hands the release file out only to logged-in users; this copy has the release's size and the same hash as a second copy by someone else), fetched and hash-checked by `uv run setup.py` |
| Freepik NSFW image detector (EVA02 base, 448) | revision `250a8605` of `sitatech/freepik_nsfw_detector_onnx` | One level per photo, four levels (neutral, low, medium, high = our none, mild, nude, explicit) | `tools/nsfw-freepik` | - / MIT (model `Freepik/nsfw_image_detector`); the ONNX export is by a third person and states no licence of its own | Hugging Face, fetched and hash-checked by `uv run setup.py` |
| Marqo NSFW image detection (ViT tiny, 384) | revision `8edc47ee` of `KanariKanaru/nsfw-image-detection-384-onnx` | Safe or not, per photo; very small and fast | `tools/nsfw-marqo` | - / Apache-2.0 | Hugging Face (an ONNX export of `Marqo/nsfw-image-detection-384`), same step |
| AdamCodd ViT NSFW detector (ViT base, 384) | revision `8587de99` of `AdamCodd/vit-base-nsfw-detector` | Safe or not, per photo | `tools/nsfw-adamcodd` | - / Apache-2.0 | Hugging Face, the author's own `onnx/model.onnx`, same step |
| Falconsai NSFW image detection (ViT base, 224) | revision `1ceb3c7f` of `onnx-community/nsfw_image_detection-ONNX` | Safe or not, per photo | `tools/nsfw-falconsai` | - / Apache-2.0 (model `Falconsai/nsfw_image_detection`); the export states no licence of its own | Hugging Face, same step |
| onnxruntime / onnxruntime-gpu, opencv-python-headless, numpy | locked in `uv.lock` | Runs the five tools above (the four `nsfw-*` on the GPU when there is one) | `tools/nsfw-*`, `tools/nudenet-640m` | MIT / Apache-2.0 / BSD-3 | - |

## Licence limits

Mosaic is for private use only, so every model here may be used (decision 73). These are the limits that would
matter the day Mosaic, or anything made with it, is given to somebody else or used for work:

| Part | Limit | What it would mean |
|---|---|---|
| InsightFace model files (`buffalo_l`) | Non-commercial research use only | Not for any paid or company use. The code (MIT) is free; other weights would be needed |
| NudeNet (code and model) | AGPL-3.0 | Giving Mosaic to others, or letting them use it over a network, would require giving them Mosaic's source under AGPL terms too. Kept apart as a separate program (a tool), which limits how far that reaches, but do not rely on that without checking |
| ONNX exports made by third persons (`nsfw-freepik`, `nsfw-falconsai`) | The export repositories state no licence; the models they were made from are MIT and Apache-2.0 | Fine for our own use. Before giving Mosaic to anyone, make the export ourselves from the original model |
| NVIDIA CUDA / cuDNN packages | NVIDIA's own licence | Free to use, may not be passed on freely |
| libvips | LGPL-2.1 | Fine as a system library; changes to libvips itself would have to be shared |

Everything else in the tables above is MIT, Apache-2.0, BSD or the PostgreSQL licence: no limits that matter here.
When a model is added, its limit is added to this table in the same change.
