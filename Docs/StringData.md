# 화면 문구 바꾸기

[제품 소개](../README.md) · [사용법](Usage.md) · [MCP 사용법](Mcp.md)

앱 화면의 문구는 [String.xlsx](../Design/Excel/String.xlsx)의 `Data` 시트에서 관리한다. 화면에는 `Kor` 열을 표시한다. `Eng` 열은 영어 초안이며 아직 화면에 쓰지 않는다.

1. `Kor` 열의 문구를 고친다. `{0}`처럼 값이 들어갈 자리는 그대로 둔다. `Id`와 `Name`은 바꾸지 않는다.
2. 엑셀을 저장하고 닫은 뒤 저장소 루트의 PowerShell에서 아래 전체를 한 번에 실행한다. 변환 도구는 실패해도 종료 코드 0을 돌려준다. 그래서 필요한 결과 파일이 모두 새로 쓰였고 비어 있지 않은지, JSON을 읽을 수 있는지 확인하고, 아니면 빌드하지 않고 멈춘다.

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $started = Get-Date
    function Confirm-Result($path) {
        if (-not (Test-Path $path)) { throw "$path 파일이 만들어지지 않았습니다. 위에 표시된 오류를 고친 뒤 다시 실행하세요." }
        if ((Get-Item $path).LastWriteTime -lt $started) { throw "$path 파일이 갱신되지 않았습니다. 위에 표시된 오류를 고친 뒤 다시 실행하세요." }
        if ([string]::IsNullOrWhiteSpace((Get-Content $path -Raw -Encoding UTF8))) { throw "$path 파일이 비어 있습니다. 위에 표시된 오류를 고친 뒤 다시 실행하세요." }
    }
    Push-Location Design/ExportTools/ExcelToJson; try { .\ExcelToJson.exe --no-pause } finally { Pop-Location }
    Confirm-Result Datas/String.json
    $strings = Get-Content Datas/String.json -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($strings.Count -eq 0) { throw "Datas/String.json에 문구가 없습니다. String.xlsx의 Data 시트를 확인하세요." }
    Push-Location Design/ExportTools/JsonToCSharp; try { .\JsonToCSharp.exe --no-pause } finally { Pop-Location }
    foreach ($name in 'BaseDefinition', 'DefinitionContainer', 'DefinitionLoader', 'StringDefinition') { Confirm-Result "DataContainer/Generated/$name.cs" }
    dotnet build Baton.slnx -c Release
}
```

`Datas`와 `DataContainer/Generated`는 변환 결과이므로 직접 고치지 않는다. 역할 이름은 화면마다 읽는 곳이 다르다. 티켓 편집 화면의 이름은 엑셀에 있고, 작업자 화면과 티켓의 담당 순서에 나오는 이름은 코드에 있다. 티켓 상태·단계·우선순위의 이름, AI 작업 카드의 내용, 서버와 MCP가 보내는 안내도 코드에 있다.
