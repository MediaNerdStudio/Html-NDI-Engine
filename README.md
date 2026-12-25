# HTML-NDI Engine

Desktop application for converting HTML pages to NDI sources. A fork/reimagining of
[Tractus.HtmlToNdi](https://github.com/tractusevents/Tractus.HtmlToNdi) (MIT) as a
full WPF desktop app that can run **multiple HTML→NDI converters** in one process,
each with its own options and HTTP control API.

Requires the [NDI Runtime](https://ndi.video/) to be installed. NDI Tools 5/6
Runtime installs are discovered automatically (`Processing.NDI.Lib.x64.dll`);
`NDI_RUNTIME_DIR` or `NDILIB_DIR` can point at a custom runtime directory.

## Features

- Multiple simultaneous HTML→NDI converters
- Per-converter options:
  - **Framerate**: 23.976, 24, 25, 29.97, 30, 50, 59.94, 60 (NDI declares the
    correct fractional rate, e.g. 30000/1001)
  - **Resolution**: UHD / FHD / HD / PAL / NTSC presets or custom width × height
  - **HTTP port**: auto-assigns a free port per converter, or set one manually
  - **Autostart** on application launch
- Per-converter command inputs: navigate to URL, scroll, click at x/y, type text,
  refresh page
- Configuration persisted in `converters.json` next to the executable

## HTTP control API

Each running converter exposes the same endpoints as the original CLI tool on its
own port (shown in the UI):

| Endpoint | Description |
|---|---|
| `POST /seturl` `{ "url": "..." }` | Navigate to URL |
| `GET /scroll/{increment}` | Scroll page |
| `GET /click/{x}/{y}` | Left-click at coordinates |
| `POST /keystroke` `{ "toSend": "..." }` | Send keystrokes |
| `GET /type/{text}` | Type text |
| `GET /refresh` | Reload page |
| `GET /status` | JSON status |

NDI KVM (`ndi_kvm` metadata) input is forwarded to the browser as mouse clicks.

## Build

```
dotnet build -c Release
```

.NET 8 SDK, Windows x64. Output: `bin/Release/net8.0-windows/HtmlNdiEngine.exe`.
