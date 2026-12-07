# Home Gallery

Home Gallery browses a local photo, video and comic library. The Windows preview runs at [127.0.0.1:8111](http://127.0.0.1:8111/) with generated artwork. Its files and SQLite database live under `%LOCALAPPDATA%\HomeGallery\Demo`. You can favorite items, edit tags, compare duplicates, move items to trash and undo those moves there.

## Run the preview

Install the .NET SDK selected in `global.json`, Node.js compatible with `frontend/package.json`, FFmpeg and FFprobe. The Windows x64 image decoder is included through NuGet.

```powershell
.\scripts\Build.ps1
.\scripts\Start-Preview.ps1
```

Both scripts accept `-DotNet` for a specific SDK executable. Use `-DemoDirectory` and `-Port` on the preview script for a second isolated library. Generating the demo seeds photos, a playable clip, a duplicate pair, albums and a four-page comic. Existing demo edits persist on restart. Local vision tagging is disabled in demo mode.

## Repository

| Project | Responsibility |
| --- | --- |
| `src/HomeGallery.Domain` | Media items, identities and catalog snapshots |
| `src/HomeGallery.Application` | Catalog and media contracts and browsing rules |
| `src/HomeGallery.Infrastructure` | SQLite indexing, recoverable file moves, duplicate detection, media conversion and local vision integration |
| `src/HomeGallery.Api` | ASP.NET Core endpoints, authorization, hosting and maintenance commands |
| `frontend/src/app` | Navigation, MUI theme, Redux store and RTK Query API |
| `frontend/src/features` | Library, albums, comic reader, media viewer, duplicate review and background tools |
| `tests/HomeGallery.Tests` | .NET tests using generated files and synthetic service responses |

The frontend uses React, TypeScript, Material UI, React Router, Redux Toolkit, RTK Query, Yet Another React Lightbox and Plyr. The API serves the compiled frontend from the same origin. Hash routes and relative assets support the App Manager module mount.

## Library behavior

The scanner indexes `sfw`, `nsfw` and `comics` beneath the configured library root. A folder directly beneath `nsfw` becomes an album. Comic folders retain their nested names and natural page order. Folder tags and editable tags are stored separately. Favorites, custom tags, undo tokens and file identities are compatible with the existing catalog schema.

Thumbnails, display JPEGs, video frames and playable video copies live under the state directory. Opening or preparing a video preserves its original. Duplicate scanning produces review groups. Moving an item to trash returns an undo token. The separate offline command `deduplicate` reports byte-identical duplicates. `deduplicate --execute` explicitly moves verified copies to recoverable trash, and `deduplicate --restore JOURNAL` restores them. Run maintenance with the gallery stopped and the same root and state configuration.

## App Manager configuration

A managed instance binds to loopback, requires the App Manager internal header, and checks the origin of writes. Configure the following .NET environment variables for an approved cutover. Stop the previous Gallery before using its real library and state. Back up SQLite using its backup API or a clean shutdown and copy of the state directory.

| Setting | Value |
| --- | --- |
| `Gallery__Mode` | `Managed` |
| `Gallery__Root` | Absolute path to the media root |
| `Gallery__State` | Absolute path to the existing catalog and preview state |
| `Gallery__HubKeyPath` | Path to App Manager’s internal key |
| `Gallery__Port` | App Manager’s configured Gallery backend port, normally `8091` |
| `Gallery__FFmpeg`, `Gallery__FFprobe` | Optional executable paths |
| `Tagging__Enabled` | Enable explicitly for the managed instance |
| `Tagging__Encoder`, `Tagging__InstructionsDirectory` | The installed vision encoder name and folder containing the editable scope instructions and allowed tags |
| `Tagging__BridgeState` | Existing Bridge state directory containing the shared GPU lease |
| `Tagging__Comfy`, `Tagging__Ollama` | Optional loopback model service URLs |

Starting a tagging job acquires the Bridge lease, waits for ComfyUI to be idle, and loads the current scope instructions for each frame. The automated tests use a simulated model service. A real GPU run belongs to managed acceptance testing.

## Verification

`scripts/Build.ps1` installs frontend packages from the lockfile, runs the unit tests, builds the production bundle, runs the .NET tests, and creates the runnable preview in `artifacts/preview`. From `frontend`, `npm run test:ui` exercises the UI against fixtures using Playwright. Run `npm run test:integration` with the demo open to exercise its real API at desktop and phone widths. Set `GALLERY_TEST_URL` to check a different demo port or module mount.
