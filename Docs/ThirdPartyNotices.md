# 외부 구성 요소 고지

바통 자체에는 Baton Source License 1.0(저장소의 `LICENSE`)을 적용한다. 바통에는 아래 외부 구성 요소가 들어 있으며, 각각의 라이선스를 따른다. 릴리스의 `Baton.exe`에는 모두 들어 있고, 리눅스 서버(`Baton.Server.dll`)에는 표에서 서버로 표시한 것만 들어 있다. 패키지에 들어 있던 라이선스와 고지 원문도 릴리스의 `Baton.exe`에 넣으며, 앱의 **설정 → 앱 업데이트 → 라이선스 보기**를 누르면 이 고지 뒤에 이어서 나온다. SQLite는 Windows의 `winsqlite3.dll`과 리눅스의 `libsqlite3.so.0`을 쓰며 바통 프로그램에 넣지 않는다. Docker Hub의 서버 이미지(`trim0917/baton-server`)에는 Microsoft의 .NET 이미지에 있는 Ubuntu 패키지와 SQLite(`libsqlite3-0`)도 들어 있다. 이미지 안의 `/usr/share/dotnet`에 .NET의 라이선스와 고지가, `/usr/share/doc`에 Ubuntu 패키지와 SQLite의 것이 있다. `docker-compose.yaml`이 쓰는 MySQL은 바통에 들어 있지 않다. 서버를 켜는 PC가 Docker Hub의 공식 이미지를 직접 받으며, 그 이미지의 라이선스(GPLv2)를 따른다.

| 구성 요소 | 쓰는 곳 | 라이선스와 저작권 |
| --- | --- | --- |
| .NET Runtime | 앱, 서버 | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT). Copyright © .NET Foundation and Contributors |
| Microsoft.Extensions.DependencyInjection.Abstractions, Microsoft.Extensions.Logging.Abstractions | 앱, 서버 | [MIT](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT). © Microsoft Corporation. All rights reserved. |
| Dignus, Dignus.Sockets | 앱, 서버 | [MIT](https://github.com/EomTaeWook/Dignus-Public/blob/main/LICENSE). © 2021–2026 EomTaeWook |
| Dignus.Actor.Abstractions, Dignus.Actor.Core, Dignus.ActorServer | 앱, 서버 | [MIT](https://github.com/EomTaeWook/Dignus.ActorServer/blob/main/LICENSE). © 2026 EomTaeWook |
| MySqlConnector | 앱, 서버 | [MIT](https://github.com/mysql-net/MySqlConnector/blob/master/LICENSE). Copyright 2016–2026 Bradley Grainger |
| Avalonia | 앱 | [MIT](https://github.com/AvaloniaUI/Avalonia/blob/master/licence.md). Copyright 2013-2026 © The AvaloniaUI Project |
| ANGLE (Avalonia.Angle.Windows.Natives) | 앱 | BSD 3-Clause. 원문은 **라이선스 보기**에 있다. |
| SkiaSharp, HarfBuzzSharp | 앱 | [MIT](https://github.com/mono/SkiaSharp/blob/main/LICENSE.md). © Microsoft Corporation. Skia, HarfBuzz와 함께 들어 있는 다른 코드의 고지는 **라이선스 보기**에 있다. |
| MicroCom.Runtime | 앱 | [MIT](https://github.com/kekekeks/MicroCom). Copyright 2021 © Nikita Tsukanov |
| Tmds.DBus.Protocol | 앱 | [MIT](https://github.com/tmds/Tmds.DBus). Tom Deseyn |

## MIT License

위에서 MIT로 표시한 구성 요소에는 아래 고지가 적용된다.

Permission is hereby granted, free of charge, to any person obtaining a copy of this software and associated documentation files (the "Software"), to deal in the Software without restriction, including without limitation the rights to use, copy, modify, merge, publish, distribute, sublicense, and/or sell copies of the Software, and to permit persons to whom the Software is furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY, FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM, OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE SOFTWARE.
