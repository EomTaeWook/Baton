# Baton

[한국어](README.md) | **English**

**Baton is a Windows desktop app where planning, development and QA hand work over on a single ticket and see the team schedule together.**

Manage tickets and schedules from several projects on one board, and see how many tickets each person has on each day. Codex and Claude Code can read and edit the same tickets and schedules through MCP.

The app and the detailed guides under `Docs` are in Korean. This page shows each button name in Korean with its meaning in English.

## Actual app screens

These screens show the app running with sample data.

### List and details

![Baton's list screen with the ticket list and before-and-after screenshots of the selected ticket](Docs/images/readme-list.png)

Select a ticket to see the problem, the expected result, before-and-after screenshots and the steps to reproduce on one screen. The button at the top right hands the ticket to the next stage.

### Board

![Baton's board screen with cards grouped by stage, from waiting for development to closed](Docs/images/readme-board.png)

See which stage each ticket is in. Click a card to edit it. Click a column title to change [the names, colors and order of the stages](Docs/Usage.md#보드-단계-바꾸기) to suit your team.

### Weekly plan

![Baton's weekly plan with each team's tickets and events placed on one week](Docs/images/readme-weekly.png)

Drag a ticket from **일정 미정** (Unscheduled) at the bottom onto a day, then pull its ends to set the period. Green blocks are team events that are separate from tickets, such as meetings and maintenance.

### Schedule by person

![Baton's schedule by person with daily ticket counts and ticket periods](Docs/images/readme-workers.png)

See how many tickets each person has on each day. Expand a name to see the role and period for each ticket.

### Milestones

![Baton's milestone screen with the due date, closed ticket count and tickets of each milestone](Docs/images/milestones.png)

Group tickets by build, release or feature, and see how much is finished before the due date. The usage guide explains [how to create a milestone and add tickets](Docs/Usage.md#마일스톤).

### AI work card

![Baton's work card screen with a ticket written up as text for an AI](Docs/images/readme-work-card.png)

Baton writes the ticket up as Markdown for an AI. Check the text, copy it and paste it. If you connect MCP, the AI reads the same card directly.

## Highlights

- **Hand over on one ticket**: Record the people and dates for planning, development, planning review and QA on one ticket, with a history entry each time it moves to another stage.
- **Compare screenshots**: Put the screens before and after the fix side by side.
- **Schedule by dragging**: Drop a ticket on a day and adjust its period. It is saved right away.
- **See overlapping work**: Even for people on several projects, daily ticket counts are on one line.
- **Share the same data with AI**: Codex and Claude Code read and edit the tickets and schedules that people see, through MCP.

## Features

- **Tickets**: priority, team, found and fixed builds, steps to reproduce, multiple PNG and JPG screenshots, history
- **List and board**: search, filters for milestone, status, priority and build, sorting by number or priority
- **내 것만** (Mine only): show only the tickets assigned to you, or only those waiting for you now, in the list, board and team schedule, and tell people with the same name apart by unique ID
- **Board stages**: change names, colors and order, and hide stages you do not use
- **Teams**: create teams and add members, put one person in several teams, and see a team's members first when you choose who works on its ticket
- **Milestones**: group a project's tickets and see the days left until the due date and how many tickets are closed
- **Team schedule**: weekly plan, view by person and list view, team members with no tickets, plus meetings, maintenance and releases that are separate from tickets
- **Projects**: register several projects on one board and narrow the view by project or team
- **Storage**: SQLite that a team can share with nothing to install, MySQL when you need it, MySQL that starts with the Linux server, and copying data to an empty database
- **Server**: a server built into the app, the same board on other PCs with an access key and TLS, and a separate server for Linux
- **AI connection**: copy AI work cards, and 13 MCP tools for Codex and Claude Code
- **Updates**: checks for a new version at startup, then downloads it, replaces the app and restarts from inside the app

## Install and get started

The Baton app runs on Windows x64. It is a single `Baton.exe` that contains the app, the server, MCP and .NET, so you do not need to install .NET or a database. Follow the guide for the way you want to use it.

**Downloads** (current version `v1.0.10`)

| What | Where |
| --- | --- |
| Windows app `Baton.exe` | [GitHub Releases](https://github.com/EomTaeWook/Baton/releases/latest) |
| Linux server `trim0917/baton-server:v1.0.10` | [Docker Hub](https://hub.docker.com/r/trim0917/baton-server) |
| Server setup file `docker-compose.yaml` | [GitHub repository](https://raw.githubusercontent.com/EomTaeWook/Baton/main/Baton.Server/docker-compose.yaml) |

The app and the server must be the same version. `docker-compose.yaml` downloads the server image for you, so you do not need to get it separately.

**Ways to use Baton**

| How you use it | Where to install | Where tickets are stored |
| --- | --- | --- |
| [On your own](#install-on-windows) | Your PC | The data folder on your PC |
| [Board on one team PC](#use-with-a-team) | Every team member's PC | The data folder on the PC that keeps the board |
| [Board on a Linux server](#run-the-server-on-linux) | The Linux server and every team member's PC | MySQL, which starts with the server |

You can share a board you started on your own with your team later. To use Baton from Codex or Claude Code as well, install the app and then [connect MCP](#connect-mcp).

### Install on Windows

1. Download `Baton.exe` from **Assets** in the [latest release](https://github.com/EomTaeWook/Baton/releases/latest). This one file is all you need. You do not need `Source code` to run the app.
2. Move `Baton.exe` to the folder where you will keep it, for example `C:\Apps\Baton`. If you move it to another folder later, you have to choose the data folder, register MCP and set up team access again.
3. Run `Baton.exe`. The file is not signed, so your browser may ask you to confirm the download and Windows SmartScreen may show a warning. If the file came from the release above, keep it in the browser and choose **More info → Run anyway** in SmartScreen.
4. Click **프로젝트 등록** (Register project) in the middle of the screen. Enter the project name, choose the folder that contains its source and click **등록** (Register). Setup is done. To add more projects, open the **전체 프로젝트** (All projects) list at the top and click **프로젝트 등록** at the bottom of it. Skip this step on PCs that will only connect to a team board.

Tickets and screenshots are stored in the **data folder**, `C:\Users\YourName\Baton`. This is not the folder that contains `Baton.exe` or the project folder you registered above.

To change the data folder, follow these steps. The app opens the same folder the next time you start it.

1. Click the **설정** (Settings) button to the left of **새 티켓** (New ticket), then choose a new folder with **폴더 선택** (Choose folder) next to **작업 폴더** (Data folder).
2. Click **서버 연결** (Connect) to open the board in that folder. If the folder has no board, Baton creates an empty one.

Your existing tickets are not moved to the new folder. To take them with you, close Baton and MCP before you change the folder, then copy `tickets.sqlite3` and the `attachments` folder from the old data folder to the new one. If you registered MCP, [register it again with the path of the new folder](#connect-mcp).

### Create your first ticket

1. In **새 티켓** (New ticket), describe the problem, the steps to reproduce and the expected result, and attach a screenshot from before the fix.
2. In the ticket details, hand it over in this order: **개발 시작** (Start development) → **기획 확인 요청** (Request planning review) → **QA 검수 요청** (Request QA) → **검수 통과** (Pass QA).
3. In **팀 일정** (Team schedule) → **주간 배치** (Weekly plan), drag the ticket onto a day.

[Usage](Docs/Usage.md) (Korean) explains each screen.

### Use with a team

When one PC accepts connections from other PCs, the whole team uses the same board. First [install the same version of Baton](#install-on-windows) on every team member's PC. Other PCs can use the board only while that PC and Baton are running, so choose a PC that is always on.

**On the PC that keeps the board**

1. In Baton, click the **설정** (Settings) button to the left of **새 티켓** (New ticket).
2. Under **다른 PC의 접속** (Access from other PCs), click **접속 허용** (Allow access). You can keep the default port, `7070`.
3. If a Windows Firewall window appears, allow access. This needs administrator rights.
4. Give your team the **서버 주소** (server address), **포트** (port) and **접속 키** (access key) shown there. Anyone with the access key can read and change every ticket, so do not share it outside the team.

![Baton's settings window with access from other PCs allowed, showing the server address, port and access key](Docs/images/team-server.png)

While access is allowed, Baton keeps running as an icon in the taskbar even after you close its window. To avoid starting it yourself each time, select **Windows에 로그인할 때 자동으로 시작** (Start automatically when I sign in to Windows) in the same window. Baton closes when you sign out of Windows.

**On the PCs that connect**

1. In Baton, click the **설정** (Settings) button to the left of **새 티켓** (New ticket) and select **원격 서버** (Remote server).
2. Enter the server address, port and access key you received, then click **연결 검사** (Test connection).
3. If the test succeeds, click **서버 연결** (Connect). The settings window closes and the team board opens.

![Baton's settings window with the remote server selected and fields for the address, port and access key](Docs/images/remote-server.png)

The board you used on this PC stays as it is and is not merged into the team board. To open it again, choose **설정** (Settings) → **로컬 서버** (Local server) → **서버 연결** (Connect). For more, see [access from other PCs](Docs/Usage.md#다른-pc의-접속-허용) and, to store the board in a MySQL server you already run, [changing the database](Docs/Usage.md#저장할-db-바꾸기) (both in Korean).

### Run the server on Linux

You can also keep the board on a Linux server that is always on. Docker starts the Baton server and MySQL together, so you do not install or configure MySQL yourself.

1. Check that the server has [Docker Engine](https://docs.docker.com/engine/install/) and Docker Compose. You are ready if this prints a version.

   ```sh
   docker compose version
   ```

2. Make a new folder and download `docker-compose.yaml`.

   ```sh
   mkdir baton && cd baton
   curl -fLO https://raw.githubusercontent.com/EomTaeWook/Baton/main/Baton.Server/docker-compose.yaml
   ```

   This file downloads the `v1.0.10` server. If the server and app versions differ, the app may not be able to connect. The version of an installed app is shown next to **바통** (Baton) at the top left.

3. To move a board you used on Windows to this server, follow [moving your board](Docs/Usage.md#쓰던-보드-옮기기) (Korean) **before you start the server**. If you start the server first, it creates an empty board and does not bring in your tickets. Skip this step for a new board.
4. Start the server. The first start takes a while because it downloads the Baton server and MySQL. If you get a Docker permission error, put `sudo` before `docker`.

   ```sh
   docker compose up -d
   ```

5. In the log, copy the value on the line after `접속 키:` (access key). Leave out the `server-1  |` at the start of the line.

   ```sh
   docker compose logs server
   ```

6. Open TCP port `7070` in the server's firewall or your cloud security group. Limit it to the networks your team uses.
7. [Install Baton](#install-on-windows) on each PC and connect as described in **On the PCs that connect** above. For the server address, enter the IP address or host name of the Linux server.
8. For a new board, one connected team member clicks **프로젝트 등록** (Register project) in the middle of the screen to register the first project. You need a project before you can create tickets. Other team members press `F5` to see it.

After that, manage the server with these commands in the folder that contains `docker-compose.yaml`.

| To do this | Run |
| --- | --- |
| Check the status | `docker compose ps` |
| Stop | `docker compose stop` |
| Start again | `docker compose start` |

To move to a new version, copy the `docker-compose.yaml` you are using and then download the new file. The download replaces any changes you made.

```sh
cp docker-compose.yaml docker-compose.yaml.bak
curl -fLO https://raw.githubusercontent.com/EomTaeWook/Baton/main/Baton.Server/docker-compose.yaml
```

If you changed anything, such as the port, check `docker-compose.yaml.bak` and make the same change in the new file before you start it. Update `Baton.exe` on each PC to the same version. This also works for a server you built from the repository yourself.

```sh
docker compose up -d
```

Tickets and the access key are in Docker volumes, so they stay when you stop or update the server. Do not use `down -v`, because it deletes the volumes. For backup, restore and running without Docker, see [Linux server](Docs/Usage.md#리눅스-서버) (Korean).

### Update and uninstall

Baton checks GitHub for a new version when it starts. If there is one, an **업데이트** (Update) button with the version number appears at the top.

1. Click the **업데이트** button. **설정** (Settings) → **앱 업데이트** (App updates) opens the same page, where you can check again at any time with **업데이트 확인** (Check for updates).
2. Click **업데이트 후 재시작** (Update and restart). Baton downloads the new version, checks that it matches the file in the release, closes, replaces the file and starts again. Your tickets, settings and MCP registration are kept.
3. If Codex or Claude Code was connected, restart it. An MCP server that was started before the update no longer handles tickets and only asks you to restart.

![Baton's settings window with the current and latest versions and the update check](Docs/images/settings.png)

If the file cannot be replaced, Baton starts the previous version again and tells you why. On a PC that allows access from other PCs, your team is disconnected until Baton has restarted. If you use Baton as a team, move the server and every PC to the same version. Update a Linux server with [the commands above](#run-the-server-on-linux).

**Update by hand**

Replace the file by hand once if you have version 1.0.6 or earlier. Version 1.0.1 and earlier cannot update themselves. In versions 1.0.2 to 1.0.6, **업데이트 후 재시작** (Update and restart) may only close Baton and leave the version unchanged. From version 1.0.7 on, the button updates Baton. Also do this if you do not have permission to write to the folder that contains `Baton.exe`.

1. Close the Baton window, Codex and Claude Code. If you allowed access from other PCs, choose **종료** (Exit) from the menu of the Baton icon in the taskbar.
2. Overwrite the existing file with the new `Baton.exe` and run it. If the downloaded file has another name, such as `Baton (1).exe`, rename it to `Baton.exe` first.

**Back up and uninstall**

To back up a board stored on your PC or move it to another PC, close the app and MCP, then copy both `tickets.sqlite3` and the `attachments` folder from the data folder. When you move it, put them in the data folder on the new PC before you run Baton there for the first time.

Baton has no installer, so it does not appear in the Windows list of apps. To remove it, follow these steps.

1. If you allowed access, clear **Windows에 로그인할 때 자동으로 시작** (Start automatically when I sign in to Windows) and click **접속 끄기** (Turn off access).
2. If you registered MCP, run `codex mcp remove baton` or `claude mcp remove baton --scope user`, depending on the tool you use.
3. Close Baton, Codex and Claude Code, then delete `Baton.exe`. If you still have `LICENSE`, `ThirdPartyNotices.md` and the `Licenses` folder from the 1.0.0 ZIP, delete them too.
4. To delete the access key and connection settings, delete the `%LOCALAPPDATA%\Workboard` folder. To delete the tickets and screenshots, delete `tickets.sqlite3` and the `attachments` folder from the data folder. You cannot get deleted data back, so make a backup first if you need it.

### If something does not work

| Problem | What to check |
| --- | --- |
| There is a new version but no **업데이트** (Update) button. | Check your internet connection and click **업데이트 확인** (Check for updates) in **설정** (Settings) → **앱 업데이트** (App updates). [Update version 1.0.1 and earlier by hand](#update-and-uninstall). |
| **업데이트 후 재시작** (Update and restart) closes Baton but the version stays the same. | This is a problem in version 1.0.6 and earlier. Download the new `Baton.exe` and [replace the file by hand](#update-and-uninstall) once. |
| The version did not change after an update. | Start Baton again and read the reason shown at the top of the window. If it happens again, [update by hand](#update-and-uninstall). |
| Windows says the file is in use when you overwrite it. | Choose **종료** (Exit) from the Baton icon in the taskbar, and close Codex and Claude Code. |
| Baton cannot find the data folder. | Connect the drive that contains the data folder and press `F5`. If you moved the folder, choose the new location in **설정** (Settings). |
| Your tickets are missing. | In **설정** (Settings), check whether **로컬 서버** (Local server) or **원격 서버** (Remote server) is selected. If it is the local server, also check that **작업 폴더** (Data folder) is the folder you used. |
| The board works on the PC that keeps it but not on other PCs. | Check that both PCs are on the same network. If you closed the firewall window without allowing access, [delete the blocking rule](Docs/Usage.md#다른-pc의-접속-허용) (Korean). |
| You cannot connect to the Linux server. | Check with `ps` that `server` and `mysql` are running, and that TCP port `7070` is open in the firewall. |
| The Baton window opens when you try to use MCP. | Check that the registered command has `--mcp` before the data folder. |
| Something the AI saved is not on the screen. | Press `F5` in the app. If it is still missing, check that the data folder registered for MCP is the one the app uses. |

## Connect MCP

Register the `baton` server in Codex or Claude Code to read and edit tickets and team schedules. First [install the app](#install-on-windows) and run it once so that it creates the data folder. Then open PowerShell in the folder that contains `Baton.exe` and run the commands for your tool.

If you changed the data folder, use its full path instead of `$HOME\Baton`. If the app is connected to a remote server, MCP uses the same server.

To change a path you already registered in Codex, run the registration command again with the new path. Claude Code does not register a name that already exists, so first remove it with `claude mcp remove baton --scope user`.

### Codex

```powershell
codex mcp add baton -- "$PWD\Baton.exe" --mcp "$HOME\Baton"
codex mcp get baton
```

Baton is registered if the second command shows the program and data folder you just entered. To check that it really connects, use [the request below](#try-it).

### Claude Code

```powershell
claude mcp add --scope user baton -- "$PWD\Baton.exe" --mcp "$HOME\Baton"
claude mcp get baton
```

You are connected if `Status` in the second command says `Connected`.

### Try it

After registering, open a new conversation and ask:

> Show me the projects registered in Baton and the tickets of the current project

You are connected if the answer lists the projects you registered in Baton.

The app itself does not have to be running. Press `F5` in the app to see what the AI saved. For the list of tools, how to specify a project and how to change a registered path, see [Using MCP](Docs/Mcp.md) (Korean).

## Build from source

You need Windows and the .NET 10 SDK (10.0.401 or later). Build in PowerShell at the root of the repository, then run the app.

```powershell
dotnet build Baton.slnx -c Release
.\Baton\bin\Release\net10.0\Baton.exe
```

An app built this way stores tickets and screenshots in the `Workspace` folder of the repository. Use that folder instead of `$HOME\Baton` when you register MCP. To make the file for a release, run this command in PowerShell 7.

```powershell
pwsh -File Tools/Packaging/Publish-Windows.ps1
```

Build the server image at the root of the repository. If you then run `docker compose -f Baton.Server/docker-compose.yaml up -d`, it uses this image instead of the one on Docker Hub.

```sh
docker build -f Baton.Server/Dockerfile -t trim0917/baton-server:v1.0.10 .
```

## Technology

- **Language and runtime**: C# / .NET 10
- **Platforms**: Windows app, Windows and Linux server
- **UI**: Avalonia
- **Networking**: Dignus.Sockets, Dignus.ActorServer
- **Storage**: the SQLite included in the operating system, MySQL (MySqlConnector)

The app screens and MCP never open the database directly. They read and save through the server inside the same program or on another PC. The source of the on-screen text is `Design/Excel/String.xlsx`, and [Changing on-screen text](Docs/StringData.md) (Korean) explains how to edit it and rebuild.

## License

Baton is source-available software under the [Baton Source License 1.0](LICENSE).

- You can use it for free for personal, educational and internal company work, and to develop commercial games and products.
- You can modify the source and redistribute it for free, as long as you keep the license and copyright notices and state your main changes.
- Selling, renting or charging for Baton itself, or for modified, repackaged or renamed apps substantially based on it, needs separate written permission from the copyright holder.
- The sales restriction does not apply to tickets, schedules, screenshots and databases that you enter or export. You are responsible for checking the rights to your data, controlling access to it and backing it up.

The exact terms are in [LICENSE](LICENSE). Third-party components that ship with Baton have their own licenses, listed in the [third-party notices](Docs/ThirdPartyNotices.md). All license texts are inside `Baton.exe`. To read them, open **설정** (Settings) → **앱 업데이트** (App updates) and click **라이선스 보기** (View licenses).
