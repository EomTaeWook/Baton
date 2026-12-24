# 바통 MCP

[제품 소개](../README.md) · [사용법](Usage.md) · [화면 문구 바꾸기](StringData.md)

Codex와 Claude Code에 바통 MCP 서버를 등록하면 대화에서 티켓과 마일스톤, 팀 일정을 읽고 수정할 수 있다. 전송 방식은 STDIO다. 두 도구가 필요할 때 서버를 시작하므로 미리 실행해 둘 필요가 없다.

## 등록하기

[README](../README.md#설치와-시작)의 순서대로 `Baton.exe`를 내려받아 한 번 실행해 작업 폴더를 만든 뒤 등록한다. 등록할 때 필요한 값은 두 가지다.

- 실행 파일은 내려받아 둔 `Baton.exe`다. 앱과 같은 파일이며 첫 번째 인수로 `--mcp`를 붙이면 창 없이 MCP 서버로 동작한다.
- 두 번째 인수는 앱에서 여는 작업 폴더의 절대 경로다. 기본값은 사용자 폴더의 `Baton`이다. 공백이 있어도 인수 하나로 전달한다.

아래 명령은 `Baton.exe`가 있는 폴더의 PowerShell에서 실행한다. `$PWD`는 현재 폴더, `$HOME`은 사용자 폴더의 전체 경로로 바뀌어 저장된다. 소스에서 빌드했다면 저장소 루트에서 실행하고 `$PWD\Baton.exe`를 `$PWD\Baton\bin\Release\net10.0\Baton.exe`로, `$HOME\Baton`을 `$PWD\Workspace`로 바꾼다.

### Codex

```powershell
codex mcp add baton -- "$PWD\Baton.exe" --mcp "$HOME\Baton"
codex mcp get baton
```

두 번째 명령에 방금 등록한 실행 파일과 작업 폴더가 표시되는지 확인한다. 설정은 사용자 폴더의 `.codex\config.toml`에 저장되며 Codex CLI, ChatGPT 데스크톱 앱, IDE 확장이 함께 쓴다. `Baton.exe`를 `C:\Apps\Baton`에 두었으면 다음 내용이 들어간다.

```toml
[mcp_servers.baton]
command = 'C:\Apps\Baton\Baton.exe'
args = ['--mcp', 'C:\Users\사용자이름\Baton']
```

### Claude Code

```powershell
claude mcp add --scope user baton -- "$PWD\Baton.exe" --mcp "$HOME\Baton"
claude mcp get baton
```

`--scope user`로 등록하면 모든 프로젝트에서 쓴다. 이 옵션을 빼면 명령을 실행한 프로젝트에서만 쓴다. 두 번째 명령의 `Status`에 `Connected`가 나오면 연결된 것이다. 아직 신뢰하지 않은 폴더에서는 `Not checked`로 나오므로, 그 폴더에서 `claude`를 실행해 신뢰한 뒤 다시 확인한다.

### 등록한 경로 바꾸기

이미 등록한 서버가 있으면 이름과 작업 폴더는 그대로 두고 실행 파일을 `Baton.exe`로 바꾼다. 작업 폴더 앞에 `--mcp`가 없으면 함께 넣는다. `--mcp`가 없으면 MCP 대신 앱 화면이 열린다. 위의 등록 명령을 다시 실행하면 둘 다 바뀐다. 등록한 이름이 `baton`이 아니면 명령의 `baton`을 그 이름으로 바꿔 쓴다.

- Codex는 같은 이름으로 다시 등록하면 새 내용으로 바뀐다.
- Claude Code는 같은 이름이 있으면 등록하지 않는다. `claude mcp remove baton --scope user`로 지운 뒤 다시 등록한다.

## 사용하기

화면 앱은 꺼 두어도 된다. MCP는 공용 작업 폴더에 저장된 접속 모드에 따라 이 PC의 서버나 원격 서버에 연결하고, 호출할 때마다 최신 자료를 읽는다. 같은 작업 폴더의 서버가 켜져 있지 않으면 MCP가 자기 안에서 켠다. 다른 쪽에서 저장한 뒤 앱에서 `F5`를 누르면 최신 내용이 보인다. 앱에서 작업 폴더를 바꿔도 MCP의 작업 폴더는 바뀌지 않는다. 같은 보드를 쓰려면 새 경로로 다시 등록한다.

앱을 [업데이트](Usage.md#업데이트)하면 그 전에 켜진 MCP는 더는 티켓과 일정을 다루지 않고 다시 시작하라고 안내한다. Codex나 Claude Code를 다시 시작하면 새 버전으로 연결된다. 등록은 바꾸지 않아도 된다.

먼저 `list_projects`로 등록 정보를 확인한다. `project`에는 등록명 또는 현재 작업 폴더의 절대경로를 전달한다. 하위 폴더는 가장 가까운 등록 상위 폴더로 연결된다. 다른 PC에서 경로가 다르면 프로젝트 이름을 사용한다. `list_tickets`와 `list_milestones`, `list_schedules`는 `project`를 생략하면 전체를 조회한다. 개별 티켓과 캡처 조회, 생성과 변경에는 `project`가 필수다. 번호와 프로젝트가 다르면 처리하지 않는다. 이 구분은 실수 방지용이며 서버에 접근하는 사용자는 등록된 모든 프로젝트를 지정할 수 있다.

| 도구 | 사용 방법 |
| --- | --- |
| `list_projects` | 등록된 프로젝트의 이름과 폴더, 등록된 사람의 이름과 고유 아이디, [팀과 멤버](Usage.md#팀과-멤버)를 조회한다. 등록은 화면 앱에서 한다. |
| `list_tickets` | 전체 목록을 보거나 `query`, `status`, `priority`, `milestone`, `team`, `assignee`(개발자), `participant`(모든 참여자), `currentAssignee`(현재 담당자), `startDate`, `dueDate`, `build`로 검색한다. 마일스톤, 팀과 날짜는 일치하는 값만 찾는다. 빈 문자열은 미지정이다. [보드 단계](Usage.md#보드-단계-바꾸기)를 바꾼 보드에서는 상태값마다 화면에 보이는 이름도 받는다. |
| `get_ticket` | `id`에 `QA-002` 같은 번호를 전달한다. 작업 카드 전문, 캡처 수, 다음 상태와 현재 `revision`을 받는다. |
| `get_screenshot` | `id`, `stage`(수정 전 `before`, 수정 후 `after`), `index`(첫 장은 1)로 해당 티켓의 캡처 한 장을 읽는다. |
| `create_ticket` | `title`과 함께 `actual`, `steps`, `expected`, `workNotes`, `foundBuild`, `priority`, `milestone`, `team`, `assignee`, `startDate`, `dueDate`를 지정할 수 있다. 새 티켓은 미처리로 등록한다. |
| `update_ticket` | `id`와 `revision`에 변경할 항목만 추가한다. 발행 항목 외에 `status`, `fix`, `fixedBuild`, `review`도 바꿀 수 있다. |
| `request_review` | 수정 완료 상태에서 `id`와 `revision`을 전달하면 재검수로 넘어간다. `fix`, `fixedBuild`를 함께 기록할 수 있다. 외부 알림은 보내지 않는다. |
| `list_milestones` | [마일스톤](Usage.md#마일스톤)의 번호, 목표일, 설명, 넣은 티켓과 종료한 티켓의 수, 현재 `revision`을 조회한다. 안의 티켓은 `list_tickets`에 `milestone`을 지정해 본다. |
| `create_milestone` | `name`을 지정한다. `dueDate`, `description`은 선택이다. |
| `update_milestone` | `number`와 `revision`에 바꿀 항목만 추가한다. `state`는 `진행 중`이나 `완료`다. 삭제는 앱에서만 지원한다. |
| `list_schedules` | 선택한 `team`의 독립 일정과 티켓 전체 기간, 단계별 담당자와 일정을 조회한다. 생략하면 모든 팀을 조회한다. 날짜가 없는 티켓도 필요하면 `list_tickets`를 함께 쓴다. |
| `create_schedule` | `team`, `title`, `startDate`를 지정한다. `endDate`, `notes`는 선택이다. |
| `update_schedule` | 독립 일정의 `number`, `revision`과 바꿀 항목을 지정한다. `endDate`에 빈 문자열을 주면 당일 일정이 된다. 삭제는 앱에서만 지원한다. |

티켓을 마일스톤에 넣으려면 `create_ticket`이나 `update_ticket`의 `milestone`에 그 프로젝트의 마일스톤 이름을 적는다. 빈 문자열이면 뺀다. 없는 이름이면 저장하지 않는다.

`create_ticket`과 `update_ticket`에서 `planner`, `assignee`, `reviewer`, `tester`로 역할을 지정한다. 이름이나 `@고유아이디`를 쓴다. 이름이 같은 사람이 여럿이면 저장하지 않고 후보를 알려 주므로 아이디로 다시 지정한다. `유진 @yujin`처럼 함께 적으면 이름과 아이디가 맞아야 저장한다. 등록된 사람과 아이디는 `list_projects`에서 확인하며, 등록은 앱에서만 한다. 각 단계의 날짜는 `planningStart`·`planningEnd`, `developmentStart`·`developmentEnd`, `reviewStart`·`reviewEnd`, `qaStart`·`qaEnd`로 기록한다. 날짜는 `yyyy-MM-dd` 형식이며 빈 문자열로 비울 수 있다.

`status`에는 화면의 단계 이름이 아니라 상태값 `미처리`, `작업 중`, `수정 완료`, `재검수`, `종료`를 쓴다. 보드에서 단계 이름을 바꿔도 상태값은 그대로다. 단계는 앱의 설정에서만 바꾼다.

**작업 예시**로 “현재 작업 폴더를 project로 지정해 QA-002 카드와 수정 전 첫 캡처를 읽고 재현 조건을 요약해 줘”라고 요청할 수 있다. 변경 요청에는 직전 조회나 저장 결과의 `revision`을 사용한다. 작업 폴더나 DB가 바뀌었거나 도중에 다른 사람이 편집했다면 다시 읽고 변경 내용을 대조한다. 재오픈하려면 상태를 미처리로 변경한다.

## 연결 확인

- MCP 코드는 앱 프로젝트의 [Mcp 폴더](../Baton/Mcp)에 있다. [서버](../Baton.Server/Baton.Server.csproj)의 소스도 앱에 함께 컴파일한다.
- 소스를 빌드하는 명령은 저장소 루트에서 `dotnet build Baton.slnx -c Release`다. 실행 중인 앱과 MCP가 `Baton.exe`를 잠그므로 빌드하기 전에 앱, Codex, Claude Code를 닫는다. 프로젝트를 옮기면 설정의 실행 파일과 작업 폴더 경로도 함께 바꾼다.
- 열린 세션에서 도구가 보이지 않으면 새 세션을 연다. Claude Code에서는 `/mcp`로 연결 상태를 볼 수 있다. 자세한 설정은 [Codex MCP 안내](https://developers.openai.com/codex/mcp/)와 [Claude Code MCP 안내](https://code.claude.com/docs/ko/mcp)에 있다.
- MCP는 호출한 도구와 표준 입출력으로 연결되고 자료는 바통 서버를 통해서만 읽고 쓴다. 시작 인자로 받은 작업 폴더에 한정해 동작하며, 프로젝트 선택에 사용한 경로에서 소스 파일을 읽거나 임의의 SQL을 실행하지 않는다.
