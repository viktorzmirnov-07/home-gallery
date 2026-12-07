# Home Gallery

Home Gallery browses photos, videos and comics from folders on your Windows PC.

## Set up Home Gallery

1. **Open Gallery.** Choose **Home Gallery** in Windows Start or App Manager. Public albums open immediately. Select **Unlock Gallery** in the sidebar to manage folders and settings. Enter your existing Gallery password. For first-time setup, open **Set Home Gallery Password** from Windows Start, enter the new password twice, then reload Gallery. [Open Gallery on this PC](http://127.0.0.1:8091/)
2. **Choose who can browse the folder.** **All media** starts public. **NSFW**, **Comics** and new sections start private. Under **Settings → Sections**, use **Add section** or edit an existing section and set **Require password to view this section**. [Open Sections](http://127.0.0.1:8091/settings/sections)
3. **Add your photo or video folder.** Under **Settings → Library folders**, choose **Add scan folder**. Use **Browse** to select a folder on the Gallery PC or enter its full path. Pick its **Library section**, then select **Add scan folder** to index it and its subfolders. Open that section to see the results. [Open Library folders](http://127.0.0.1:8091/settings)
4. **Group a directory as an album.** Choose **Add album folder** on the same settings page, select the folder and section, then choose **Flatten into one album** or set **Subalbum depth**. For a linked `2022` folder, depth 2 shows both `Travel` and `Travel/Rome`. Select **Add album folder** and open **Album view**. An album's access icon offers **Require password** for that album and its descendants.

**Optional vision tagging.** Under **Settings → Vision tagging**, choose **OpenAI** as the provider, select a vision model, enter your **API key**, and choose **Save vision settings → Test connection**. This checks access to the saved model without sending photos. For local tagging, choose **Local Ollama**, select **List installed models**, pick an installed vision model and save. [Open Vision tagging](http://127.0.0.1:8091/settings/vision)

To start an OpenAI job, open **Library tools → Review cloud tagging → Start cloud tagging**. The job sends previews or sampled video frames from **All media**, including its private albums, to the selected provider. NSFW and other sections use local models. [Open Library tools](http://127.0.0.1:8091/tools)

## Run the preview

The Windows preview runs at [127.0.0.1:8111](http://127.0.0.1:8111/) with generated artwork. Its files and SQLite database live under `%LOCALAPPDATA%\HomeGallery\Demo`. You can favorite items, edit tags, compare duplicates, move items to trash and undo those moves there.

Install the .NET SDK selected in `global.json`, Node.js compatible with `frontend/package.json`, FFmpeg and FFprobe. The Windows x64 image decoder is included through NuGet.

```powershell
.\scripts\Build.ps1
.\scripts\Start-Preview.ps1
```

Both scripts accept `-DotNet` for a specific SDK executable. Use `-OutputDirectory` on the build script to stage a new version while the preview is running. Use `-DemoDirectory` and `-Port` on the preview script for a second isolated library. Generating the demo seeds photos, a playable clip, a duplicate pair, albums and a four-page comic. Existing demo edits persist on restart. Use `-SetPassword` on the preview launcher to set its initial owner password.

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

The frontend uses React, TypeScript, Material UI, React Router, Redux Toolkit, RTK Query, Yet Another React Lightbox and Plyr. Gallery serves the React app at the site root. App Manager can launch it and open its direct address. Sections, album selections and open media can be bookmarked and revisited with the browser’s Back and Forward buttons. Older hash links still open their destination.

## Library behavior

Gallery opens in read-only public browsing on the PC and through its private Tailscale address. Initially **All media** is public, while **NSFW**, **Comics** and new sections require the Gallery password. Unlock Gallery to edit settings, favorites or tags. In **Settings → Sections**, set each section’s privacy and sidebar visibility. You can also mark an album private in **Album view**. Its contents and subalbums are excluded from public search, Favorites, covers and media links. You can open hidden sections from the same list. Under **Library folders**, assign scan folders and albums to the section that should contain them. Each section has its own **Favorites** view. Renaming or hiding a section preserves its folders, albums, favorites and bookmarked links. On first run Gallery registers the existing `sfw`, `nsfw` and `comics` folders beneath the initial library root. Comic folders retain their nested names and natural page order. In the preview, external folders you explicitly connect support browsing, favorites and tags. Their original files are protected from Gallery’s trash and duplicate-removal actions.

In a photo and video section, switch between **Full view** for individual photos and videos and **Album view** for that section’s albums. To make a folder an album, choose **Add album folder**. Open an album and choose **Edit album depth** to change how many levels of subalbums appear. With `2022/Travel/Rome`, depth zero gives one combined album, depth one exposes **Travel**, and depth two also exposes **Rome**. The parent includes media from its descendants.

**Newest first** and **Oldest first** sort photos and videos by their capture date. Gallery reads the original photo or video metadata, then looks for a recognizable camera date in the filename. **Media details** shows which source supplied the date, including **File modified** when neither capture source is available. Gallery indexes dates locally as existing and new files are scanned. A link such as `/library?sort=newest` opens in date order and preserves the saved sort preference.

Thumbnails, display JPEGs, video frames and playable video copies live under the state directory. Opening or preparing a video preserves its original. Duplicate scanning produces review groups. Moving an item to trash returns an undo token. The separate offline command `deduplicate` reports byte-identical duplicates. `deduplicate --execute` explicitly moves verified copies to recoverable trash, and `deduplicate --restore JOURNAL` restores them. Run maintenance with the gallery stopped and the same root and state configuration.

## Run independently

For a quiet Windows launch, point the installer at your published app. Run this from the repository under the Windows account that owns the catalog:

```powershell
.\scripts\windows\Install-QuietLauncher.ps1 -PublishDirectory C:\Apps\HomeGallery
```

Open **Home Gallery** from Start. Its on-demand task starts the server in the background, then the shortcut opens your browser. **Set Home Gallery Password** opens the interactive password prompt. Use `-Port` to select a port other than 8091. The installer keeps your published app configuration and writes the server log to `%LOCALAPPDATA%\HomeGallery\launcher\standalone.log`. After moving a publish folder, rerun the installer with its new path.

Run the published app under the Windows account that owns the catalog. With an existing installation, keep its local configuration file and set the same media root and state directory. In the published directory, run these commands:

```powershell
dotnet HomeGallery.Api.dll setup-password
dotnet HomeGallery.Api.dll
```

Open [Home Gallery on this PC](http://127.0.0.1:8091/). The first command prompts privately on the PC and skips setup if a password exists. To change or recover the password, run `dotnet HomeGallery.Api.dll set-password` under the same Windows account. Rotation invalidates previous browser sessions. Use **Lock Gallery** in the sidebar to return to public browsing. Unlocking from a settings link returns you to that page. The demo uses its own state and password.

| Setting | Value |
| --- | --- |
| `Gallery__Mode` | `Standalone` (default) or `Demo`. Existing `Managed` configurations are also accepted. |
| `Gallery__Root` | Initial media root. New installations default to `%LOCALAPPDATA%\HomeGallery\library`. |
| `Gallery__State` | Private catalog, previews and sign-in state. Defaults to `%LOCALAPPDATA%\HomeGallery\state`. |
| `Gallery__ProtectExternalOriginals` | Protect originals outside the media root from trash and duplicate removal. Demo mode always enables this. |
| `Gallery__Port` | Direct loopback port, normally 8091. |
| `Gallery__ProxyPort`, `Gallery__PrivateOrigin` | Optional separate loopback port for Tailscale Serve and exact external HTTPS tailnet origin, including any nonstandard port. Configure the private Serve endpoint to target this proxy port. |
| `Gallery__FFmpeg`, `Gallery__FFprobe` | Optional executable paths. |
| `Tagging__Enabled` | Enable the existing ComfyUI vision workflow. |
| `Tagging__Encoder`, `Tagging__InstructionsDirectory` | Installed vision encoder and editable instructions. |
| `Tagging__BridgeState` | Existing Bridge state directory for its shared GPU lease. |
| `Tagging__Comfy`, `Tagging__Ollama` | Optional loopback model service URLs. |
## Vision tagging

Choose a provider and model in **Settings**, then start a tagging run in **Library tools**. With **Local Ollama**, select an installed vision-capable model served on this computer. The optional ComfyUI workflow uses the existing Bridge GPU lease and instruction files.

**OpenAI**, **Anthropic Claude**, **xAI Grok** and **Google Gemini** connect directly to their respective APIs. Each provider remembers its model and credential. On Windows, API keys are encrypted for the current account and the UI reports only whether a key is saved. An owner-started cloud job sends photo previews or sampled video frames from **All media**, including its private albums, to the selected provider. All other media sections, including **NSFW** and newly created sections, use local providers. The original All media section retains its cloud access if renamed. Changing the selected provider applies to the next job.

For OpenAI, save your key and model, then select **Test connection** in **Settings → Vision tagging**. Gallery asks OpenAI for the selected model’s metadata. The check sends no media and uses no inference tokens.

## Verification

`scripts/Build.ps1` installs frontend packages from the lockfile, runs the unit tests, builds the production bundle, runs the .NET tests, and creates the runnable preview in `artifacts/preview`. From `frontend`, `npm run test:ui` exercises the UI against fixtures using Playwright. Run `npm run test:integration` with the demo open to exercise its real API at desktop and phone widths. Set `GALLERY_TEST_PASSWORD` to the disposable demo password and `GALLERY_TEST_URL` to its direct address.
