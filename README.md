# Home Gallery

Home Gallery browses a local photo, video and comic library. The Windows preview runs at [127.0.0.1:8111](http://127.0.0.1:8111/) with generated artwork. Its files and SQLite database live under `%LOCALAPPDATA%\HomeGallery\Demo`. You can favorite items, edit tags, compare duplicates, move items to trash and undo those moves there.

## Run the preview

Install the .NET SDK selected in `global.json`, Node.js compatible with `frontend/package.json`, FFmpeg and FFprobe. The Windows x64 image decoder is included through NuGet.

```powershell
.\scripts\Build.ps1
.\scripts\Start-Preview.ps1
```

Both scripts accept `-DotNet` for a specific SDK executable. Use `-OutputDirectory` on the build script to stage a new version while the preview is running. Use `-DemoDirectory` and `-Port` on the preview script for a second isolated library. Generating the demo seeds photos, a playable clip, a duplicate pair, albums and a four-page comic. Existing demo edits persist on restart.

## Repository

| Project | Responsibility |
| --- | --- |
| `src/HomeGallery.Domain` | Media items, identities and catalog snapshots |
| `src/HomeGallery.Application` | Catalog and media contracts and browsing rules |
| `src/HomeGallery.Infrastructure` | SQLite indexing, recoverable file moves, duplicate detection, media conversion and vision providers |
| `src/HomeGallery.Api` | ASP.NET Core endpoints, authorization, hosting and maintenance commands |
| `frontend/src/app` | Navigation, MUI theme, Redux store and RTK Query API |
| `frontend/src/features` | Library, albums, comic reader, media viewer, duplicate review and background tools |
| `tests/HomeGallery.Tests` | .NET tests using generated files and synthetic service responses |

The frontend uses React, TypeScript, Material UI, React Router, Redux Toolkit, RTK Query, Yet Another React Lightbox and Plyr. App Manager serves the Gallery under `/gallery/`; the standalone preview serves it at the site root. Sections, album selections and open media can be bookmarked and revisited with the browser’s Back and Forward buttons. Older hash links still open their destination.

## Library behavior

Open **Settings** to connect scan folders and assign them to **All media**, **NSFW** or **Comics**. All media shows the folders assigned to the former SFW section. On first run Gallery registers the existing `sfw`, `nsfw` and `comics` folders beneath the initial library root. Comic folders retain their nested names and natural page order. In the preview, external folders you explicitly connect support browsing, favorites and tags. Their original files are protected from Gallery’s trash and duplicate-removal actions.

In **All media** or **NSFW**, switch between **Full view** for individual photos and videos and **Album view** for that section’s albums. To make a folder an album, choose **Add album folder**. Open an album and choose **Edit album depth** to change how many levels of subalbums appear. With `2022/Travel/Rome`, depth zero gives one combined album, depth one exposes **Travel**, and depth two also exposes **Rome**. The parent includes media from its descendants.

**Newest first** and **Oldest first** sort photos and videos by their capture date. Gallery reads the original photo or video metadata, then looks for a recognizable camera date in the filename. **Media details** shows which source supplied the date, including **File modified** when neither capture source is available. Gallery indexes dates locally as existing and new files are scanned. A link such as `/gallery/library?sort=newest` opens in date order and preserves the saved sort preference.

Thumbnails, display JPEGs, video frames and playable video copies live under the state directory. Opening or preparing a video preserves its original. Duplicate scanning produces review groups. Moving an item to trash returns an undo token. The separate offline command `deduplicate` reports byte-identical duplicates. `deduplicate --execute` explicitly moves verified copies to recoverable trash, and `deduplicate --restore JOURNAL` restores them. Run maintenance with the gallery stopped and the same root and state configuration.

## App Manager configuration

A managed instance binds to loopback, requires the App Manager internal header, and checks the origin of writes. Configure the following .NET environment variables for an approved cutover. Stop the previous Gallery before using its real library and state. Back up SQLite using its backup API or a clean shutdown and copy of the state directory.

| Setting | Value |
| --- | --- |
| `Gallery__Mode` | `Managed` |
| `Gallery__Root` | Absolute path to the media root |
| `Gallery__ProtectExternalOriginals` | Set to `true` to protect originals outside the media root from trash and duplicate removal. Preview mode always protects external originals. |
| `Gallery__State` | Absolute path to the existing catalog and preview state |
| `Gallery__HubKeyPath` | Path to App Manager’s internal key |
| `Gallery__Port` | App Manager’s configured Gallery backend port, normally `8091` |
| `Gallery__FFmpeg`, `Gallery__FFprobe` | Optional executable paths |
| `Tagging__Enabled` | Enable the existing ComfyUI vision workflow |
| `Tagging__Encoder`, `Tagging__InstructionsDirectory` | The installed vision encoder name and folder containing the editable scope instructions and allowed tags |
| `Tagging__BridgeState` | Existing Bridge state directory containing the shared GPU lease |
| `Tagging__Comfy`, `Tagging__Ollama` | Optional loopback model service URLs |

## Vision tagging

Choose a provider and model in **Settings**, then start a tagging run in **Library tools**. With **Local Ollama**, select an installed vision-capable model served on this computer. The optional ComfyUI workflow uses the existing Bridge GPU lease and instruction files.

**OpenAI**, **Anthropic Claude**, **xAI Grok** and **Google Gemini** connect directly to their respective APIs. Each provider remembers its model and credential. On Windows, API keys are encrypted for the current account and the UI reports only whether a key is saved. Starting a cloud job sends photo previews or sampled video frames from **All media** to the selected provider. **NSFW** accepts local providers only. Changing the selected provider applies to the next job.

For OpenAI, save your key and model, then select **Test connection** in **Settings → Vision tagging**. Gallery asks OpenAI for the selected model’s metadata. The check sends no media and uses no inference tokens.

## Verification

`scripts/Build.ps1` installs frontend packages from the lockfile, runs the unit tests, builds the production bundle, runs the .NET tests, and creates the runnable preview in `artifacts/preview`. From `frontend`, `npm run test:ui` exercises the UI against fixtures using Playwright. Run `npm run test:integration` with the demo open to exercise its real API at desktop and phone widths. Set `GALLERY_TEST_URL` to check a different demo port or module mount.
