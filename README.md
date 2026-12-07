# Home Gallery

Home Gallery is a self-hosted Windows gallery for photos, videos and comics. Browse media from folders on your PC, organize it into albums, and control which sections and albums require a password.

![Home Gallery showing a searchable grid of generated photos and a video card](docs/screenshots/library.webp)

*The screenshots use generated demo media.*

- **Browse and find media.** Search by name, filter by media type or tag, sort by capture date, and open photos or videos in the viewer. Each section has its own Favorites.
- **Organize folders into albums.** Link a directory and choose how many levels of subalbums to show. The comic reader displays pages in natural filename order.
- **Set access and maintain the library.** Choose which sections and albums require a password, review duplicates, recover files moved to Gallery trash, and optionally tag media with a vision model.

## Try the demo

Install the .NET SDK selected in `global.json`, a Node.js version compatible with `frontend/package.json`, FFmpeg and FFprobe. NuGet supplies the Windows x64 image decoder.

From the repository root, build and run the demo.

```powershell
.\scripts\Build.ps1
.\scripts\Start-Preview.ps1
```

Open [the demo gallery](http://127.0.0.1:8111/). The preview generates photos, a short playable clip, a duplicate pair, albums and a four-page comic. The files and SQLite database live under `%LOCALAPPDATA%\HomeGallery\Demo`. Edits persist between runs.

Pass `-SetPassword` to `Start-Preview.ps1` to set a demo password and try private browsing, Favorites, tagging controls and duplicate review. Use `-DemoDirectory` and `-Port` to run a second isolated library. Both scripts accept `-DotNet` for a specific SDK executable. The build script also accepts `-OutputDirectory` for staging a new build.

## Set up your own library

If you're starting from a fresh checkout, [run Gallery independently on Windows](#run-independently-on-windows) before connecting your media folders.

1. **Open Home Gallery** from Windows Start or App Manager. On a new installation, open **Set Home Gallery Password** from Windows Start and enter the new password twice. Reload Gallery and select **Unlock Gallery** to manage folders and settings. [Open Gallery on this PC](http://127.0.0.1:8091/)
2. **Choose who can browse each section.** **All media** starts public. **NSFW**, **Comics** and new sections require the Gallery password by default. Under **Settings → Sections**, add or edit a section and set **Require password to view this section**.
3. **Add your media.** Under **Settings → Library folders**, select **Add scan folder**, browse to a folder on the Gallery PC or enter its path, choose a section, and save. Gallery indexes media in that folder and its subfolders.
4. **Create an album.** On the same settings page, select **Add album folder** and choose a folder and section. Use **Flatten into one album** or set the **Subalbum depth**. Find the result under **Album view**.

![An open album in Home Gallery displaying four subalbums and their photos in the same view](docs/screenshots/nested-album.webp)

Use **Full view** to browse individual items and **Album view** to browse albums. Open an album and choose **Edit album depth** to change how many levels to expose. For a folder tree such as `2022/Travel/Rome`, depth zero combines it into one album, depth one shows **Travel**, and depth two also shows **Rome**. Parent albums can include media from their descendants.

### Access and privacy

Gallery starts in read-only public browsing on this PC or through your configured private Tailscale address. Unlock it to edit settings, Favorites or tags. Use **Lock Gallery** to return to public browsing. If you unlock from a settings link, Gallery returns you to that page.

In **Settings → Sections**, set each section’s privacy and visibility in the sidebar. You can still open hidden sections from the sections list. In **Album view**, an album’s access icon can require a password for that album and its descendants. Private album contents are excluded from public search, Favorites, covers and media links. Renaming or hiding a section preserves its folders, albums, Favorites and bookmarked links.

### How Gallery handles files

- On first run, Gallery registers any existing `sfw`, `nsfw` and `comics` folders under the initial library root. In demo mode, external folders you explicitly connect support browsing, Favorites and tags while protecting their original files from trash and duplicate removal.
- **Newest first** and **Oldest first** use the capture date from the original media metadata, then a recognizable date in the filename, then the last modification date. **Media details** shows which source supplied the date. A link such as `/library?sort=newest` restores the date order and saves the preference.
- Gallery writes thumbnails, display JPEGs, video frames and playable video copies into its state directory. Preparing or opening a video preserves the original.
- Duplicate scanning creates review groups. Moving an item to trash returns an undo token. With Gallery stopped and the same root and state configuration, the offline command `deduplicate` reports byte-identical files. Use `deduplicate --execute` to move verified copies to recoverable trash and `deduplicate --restore JOURNAL` to restore them.

## Vision tagging

Under **Settings → Vision tagging**, choose a provider and model, then start a job in **Library tools**.

- **Local Ollama** uses an installed vision model. Select **List installed models** to choose one. The optional ComfyUI workflow uses the existing Bridge GPU lease and instruction files.
- **OpenAI**, **Anthropic Claude**, **xAI Grok** and **Google Gemini** connect directly to their APIs. Gallery remembers each provider’s model and key. On Windows, it encrypts API keys for the current account and displays whether a key is saved.
- For **OpenAI**, enter your key and model, save the settings, then choose **Test connection**. Gallery checks the saved model’s metadata without sending media or using inference tokens.

Open **Library tools → Review cloud tagging → Start cloud tagging** to begin a cloud job. The job sends previews or sampled video frames from **All media**, including its private albums, to the selected provider. All other media sections use local providers. The original **All media** section retains its cloud access when renamed. Provider changes apply to the next job.

## Run independently on Windows

For a quiet Start menu launch, run the installer from the repository under the Windows account that owns the catalog. Replace the example path with your published app directory.

```powershell
.\scripts\windows\Install-QuietLauncher.ps1 -PublishDirectory C:\Apps\HomeGallery
```

Open **Home Gallery** from Start. Its on-demand task starts the server in the background and opens your browser. **Set Home Gallery Password** opens the interactive password prompt. Use `-Port` to select a port other than 8091. The installer keeps the published app configuration and writes the log to `%LOCALAPPDATA%\HomeGallery\launcher\standalone.log`. After moving the publish folder, rerun the installer with the new path.

To run without the launcher, open PowerShell in the published directory.

```powershell
dotnet HomeGallery.Api.dll setup-password
dotnet HomeGallery.Api.dll
```

Open [Home Gallery on this PC](http://127.0.0.1:8091/). The first command prompts privately and skips setup if a password already exists. To change or recover the password, run `dotnet HomeGallery.Api.dll set-password` under the same Windows account. A password change invalidates previous browser sessions. The demo has its own state and password.

For an existing installation, keep the local configuration file and use the same media root and state directory.

| Setting | Purpose |
| --- | --- |
| `Gallery__Mode` | `Standalone` by default, or `Demo`. Existing `Managed` configurations are also accepted. |
| `Gallery__Root` | Initial media root. Defaults to `%LOCALAPPDATA%\HomeGallery\library`. |
| `Gallery__State` | Private catalog, previews and sign-in state. Defaults to `%LOCALAPPDATA%\HomeGallery\state`. |
| `Gallery__ProtectExternalOriginals` | Protect originals outside the media root from trash and duplicate removal. Demo mode always enables this. |
| `Gallery__Port` | Direct loopback port, normally 8091. |
| `Gallery__ProxyPort`, `Gallery__PrivateOrigin` | Optional separate loopback port for private Tailscale Serve and exact external HTTPS tailnet origin, including any nonstandard port. Point Serve at the proxy port. |
| `Gallery__FFmpeg`, `Gallery__FFprobe` | Optional executable paths. |
| `Tagging__Enabled` | Enable the ComfyUI vision workflow. |
| `Tagging__Encoder`, `Tagging__InstructionsDirectory` | Installed vision encoder and editable instructions. |
| `Tagging__BridgeState` | Existing Bridge state directory for its shared GPU lease. |
| `Tagging__Comfy`, `Tagging__Ollama` | Optional loopback model service URLs. |

## Development

The frontend uses React, TypeScript, Material UI, React Router, Redux Toolkit, RTK Query, Yet Another React Lightbox and Plyr. ASP.NET Core serves the React app at the site root. Sections, album selections and open media can be bookmarked and revisited with Back and Forward. Older hash links still open their destination.

| Path | Responsibility |
| --- | --- |
| `src/HomeGallery.Domain` | Media items, identities and catalog snapshots |
| `src/HomeGallery.Application` | Catalog and media contracts and browsing rules |
| `src/HomeGallery.Infrastructure` | SQLite indexing, recoverable file moves, duplicate detection, media conversion and vision providers |
| `src/HomeGallery.Api` | ASP.NET Core endpoints, authorization, hosting and maintenance commands |
| `frontend/src/app` | Navigation, MUI theme, Redux store and RTK Query API |
| `frontend/src/features` | Library, albums, reader, viewer, duplicate review and background tools |
| `tests/HomeGallery.Tests` | .NET tests using generated files and synthetic service responses |

`scripts/Build.ps1` installs frontend packages from the lockfile, runs the frontend and .NET unit tests, and writes the production build to `artifacts/preview`. From `frontend`, run `npm run test:ui` for browser fixtures. Run `npm run test:integration` with the demo open to exercise its API at desktop and phone widths. Set `GALLERY_TEST_PASSWORD` to the disposable demo password and `GALLERY_TEST_URL` to its direct address.
