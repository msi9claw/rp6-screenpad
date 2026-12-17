# Third-party software

This project's own code is MIT-licensed (see `LICENSE`). It depends on the software below.
Only the ViGEm client library is included in the release zip. Everything else is downloaded on the user's PC from its original publisher, manually or by `Setup.ps1 -Install`, which verifies a pinned SHA-256 and runs the publisher's own installer.

| Software | Version | License | Included in release | Source |
|---|---|---|---|---|
| Nefarius.ViGEm.Client (`Nefarius.ViGEm.Client.dll`) | 1.21.256 | MIT | Yes, unmodified | <https://github.com/nefarius/ViGEm.NET>, NuGet `Nefarius.ViGEm.Client` |
| ViGEmBus driver | 1.22.0 | BSD-3-Clause | No, downloaded from the publisher | <https://github.com/nefarius/ViGEmBus/releases/tag/v1.22.0> |
| Apollo (installs the SudoVDA virtual display driver) | 0.4.6 | GPL-3.0 (Apollo); SudoVDA license as stated by its publisher | No, downloaded from the publisher | <https://github.com/ClassicOldSong/Apollo/releases/tag/v0.4.6> |
| FFmpeg, gyan.dev full build | 8.1.2 | GPL-3.0 (this build) | No, downloaded from the publisher | <https://github.com/GyanD/codexffmpeg/releases/tag/8.1.2>, <https://ffmpeg.org/legal.html> |

`RP6Pad.exe` talks to ViGEmBus and SudoVDA through their public driver interfaces and runs `ffmpeg.exe` as a separate process; it does not link FFmpeg.

## Nefarius.ViGEm.Client license

```
MIT License

Copyright (c) 2018 Benjamin Höglinger-Stelzer

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```
