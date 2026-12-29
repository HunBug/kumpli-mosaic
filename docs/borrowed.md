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
