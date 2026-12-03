# Third-party notices

RouterCode is licensed under the GNU General Public License v3 (see `LICENSE`). The Windows build
(`routercode-gui.exe`, a self-contained single file) also contains the following open-source components.
Their licenses are GPL-compatible; their copyright notices and license texts are reproduced or linked below.

| Component | Version | License | Project |
|---|---|---|---|
| Avalonia UI (Avalonia, Avalonia.Desktop, Avalonia.Themes.Fluent, Avalonia.Skia, Avalonia.Win32 …) | 11.3.23 | MIT | https://github.com/AvaloniaUI/Avalonia |
| SkiaSharp | 2.88.9 | MIT | https://github.com/mono/SkiaSharp |
| Skia (native graphics library inside SkiaSharp) | — | BSD-3-Clause | https://skia.org |
| HarfBuzzSharp | 8.3.1.1 | MIT | https://github.com/mono/SkiaSharp |
| HarfBuzz (native text shaping library inside HarfBuzzSharp) | — | MIT ("Old MIT") | https://github.com/harfbuzz/harfbuzz |
| ANGLE (Avalonia.Angle.Windows.Natives) | 2.1 | BSD-3-Clause | https://chromium.googlesource.com/angle/angle |
| MicroCom.Runtime | 0.11.0 | MIT | https://github.com/kekekeks/MicroCom |
| Tmds.DBus.Protocol | 0.21.3 | MIT | https://github.com/tmds/Tmds.DBus |
| .NET 8 runtime and libraries (incl. System.IO.Pipelines, System.Security.Cryptography.ProtectedData) | 8.0 | MIT | https://github.com/dotnet/runtime |

The .NET runtime itself contains further third-party components; their notices are listed at
https://github.com/dotnet/runtime/blob/main/THIRD-PARTY-NOTICES.TXT.

The Model Context Protocol (MCP) is an open specification (MIT); RouterCode contains its own implementation of it.

---

## MIT License

Applies to Avalonia UI (Copyright (c) AvaloniaUI OÜ and contributors), SkiaSharp and HarfBuzzSharp
(Copyright (c) 2015-2016 Xamarin, Inc.; Copyright (c) 2017-2018 Microsoft Corporation), MicroCom.Runtime
(Copyright (c) the MicroCom contributors), Tmds.DBus.Protocol (Copyright (c) Tom Deseyn and contributors) and
.NET (Copyright (c) .NET Foundation and Contributors):

```
Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated
documentation files (the "Software"), to deal in the Software without restriction, including without limitation
the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and
to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions
of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO
THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF
CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER
DEALINGS IN THE SOFTWARE.
```

## HarfBuzz ("Old MIT" license)

Copyright © the HarfBuzz authors (see https://github.com/harfbuzz/harfbuzz/blob/main/COPYING).

```
Permission is hereby granted, without written agreement and without license or royalty fees, to use, copy,
modify, and distribute this software and its documentation for any purpose, provided that the above copyright
notice and the following two paragraphs appear in all copies of this software.

IN NO EVENT SHALL THE COPYRIGHT HOLDER BE LIABLE TO ANY PARTY FOR DIRECT, INDIRECT, SPECIAL, INCIDENTAL, OR
CONSEQUENTIAL DAMAGES ARISING OUT OF THE USE OF THIS SOFTWARE AND ITS DOCUMENTATION, EVEN IF THE COPYRIGHT
HOLDER HAS BEEN ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.

THE COPYRIGHT HOLDER SPECIFICALLY DISCLAIMS ANY WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED
WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE. THE SOFTWARE PROVIDED HEREUNDER IS ON AN
"AS IS" BASIS, AND THE COPYRIGHT HOLDER HAS NO OBLIGATION TO PROVIDE MAINTENANCE, SUPPORT, UPDATES,
ENHANCEMENTS, OR MODIFICATIONS.
```

## BSD 3-Clause License

Applies to Skia (Copyright (c) 2011 Google Inc. and the Skia authors) and ANGLE (Copyright the ANGLE Project
Authors):

```
Redistribution and use in source and binary forms, with or without modification, are permitted provided that
the following conditions are met:

1. Redistributions of source code must retain the above copyright notice, this list of conditions and the
   following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice, this list of conditions and the
   following disclaimer in the documentation and/or other materials provided with the distribution.
3. Neither the name of the copyright holder nor the names of its contributors may be used to endorse or
   promote products derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS" AND ANY EXPRESS OR IMPLIED
WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A
PARTICULAR PURPOSE ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT HOLDER OR CONTRIBUTORS BE LIABLE FOR ANY
DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO,
PROCUREMENT OF SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR
OTHERWISE) ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH DAMAGE.
```

---

*OpenRouter* is a service and trademark of its owner; RouterCode only connects to it with the user's own API key
and is not affiliated with it. *Claude* is a trademark of Anthropic. RouterCode is an independent project.
