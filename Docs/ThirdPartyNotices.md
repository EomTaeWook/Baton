# 외부 구성 요소 고지

바통 자체에는 저장소와 릴리스 ZIP의 `LICENSE`를 적용한다. 바통의 실행 파일에는 아래 외부 구성 요소가 들어 있으며, 각각의 라이선스를 따른다. 패키지에 들어 있던 라이선스와 고지 원문은 릴리스 ZIP의 `Licenses` 폴더에 함께 넣는다. SQLite는 Windows에 들어 있는 `winsqlite3.dll`을 쓰므로 배포하지 않는다.

| 구성 요소 | 쓰는 파일 | 라이선스와 저작권 |
| --- | --- | --- |
| .NET Runtime | 전체 | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT). Copyright © .NET Foundation and Contributors |
| Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions | `Baton.Server.exe`, `Baton.TeamServer.exe` | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT). © Microsoft Corporation. All rights reserved. |
| Dignus, Dignus.Sockets | 전체 | [MIT](https://github.com/EomTaeWook/Dignus-Public/blob/main/LICENSE). © 2021–2026 EomTaeWook |
| Dignus.Actor.Abstractions, Dignus.Actor.Core, Dignus.ActorServer | `Baton.Server.exe`, `Baton.TeamServer.exe` | [MIT](https://github.com/EomTaeWook/Dignus.ActorServer/blob/main/LICENSE). © 2026 EomTaeWook |
| MySqlConnector | `Baton.Server.exe`, `Baton.TeamServer.exe` | [MIT](https://github.com/mysql-net/MySqlConnector/blob/master/LICENSE). Copyright 2016–2026 Bradley Grainger |
| Avalonia | `Baton.exe`, `Baton.TeamServer.exe` | [MIT](https://github.com/AvaloniaUI/Avalonia/blob/master/licence.md). Copyright 2013-2026 © The AvaloniaUI Project |
| ANGLE (Avalonia.Angle.Windows.Natives) | `Baton.exe`, `Baton.TeamServer.exe` | BSD 3-Clause. 원문은 `Licenses` 폴더에 있다. |
| SkiaSharp, HarfBuzzSharp | `Baton.exe`, `Baton.TeamServer.exe` | [MIT](https://github.com/mono/SkiaSharp/blob/main/LICENSE.md). © Microsoft Corporation. Skia, HarfBuzz와 함께 들어 있는 다른 코드의 고지는 `Licenses` 폴더에 있다. |
| MicroCom.Runtime | `Baton.exe`, `Baton.TeamServer.exe` | [MIT](https://github.com/kekekeks/MicroCom). Copyright 2021 © Nikita Tsukanov |
| Tmds.DBus.Protocol | `Baton.exe`, `Baton.TeamServer.exe` | [MIT](https://github.com/tmds/Tmds.DBus). Tom Deseyn |

## MIT License

위에서 MIT로 표시한 구성 요소에는 아래 고지가 적용된다.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
