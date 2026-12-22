#Requires -Version 7.0

# GitHub 릴리스에 올릴 Baton.exe를 만든다. 앱, 서버, MCP, .NET과 라이선스가 모두 이 파일 하나에 들어 있다. 업로드는 하지 않는다.
# 리눅스에서 쓰는 서버는 여기서 만들지 않는다. Baton.Server/Dockerfile을 쓴다.
[CmdletBinding()]
param(
    [string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

if (-not $IsWindows) {
    throw 'Windows에서 실행해야 합니다.'
}
$workspaceRootPath = [System.IO.Path]::GetFullPath([System.IO.Path]::Combine($PSScriptRoot, '..', '..'))
$artifactRootPrefix = [System.IO.Path]::Combine($workspaceRootPath, '.artifacts') + [System.IO.Path]::DirectorySeparatorChar
[xml]$buildProperties = [System.IO.File]::ReadAllText([System.IO.Path]::Combine($workspaceRootPath, 'Directory.Build.props'))
$applicationVersion = $buildProperties.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
if ($applicationVersion -notmatch '^\d+\.\d+\.\d+$') {
    throw "바통 버전을 읽을 수 없습니다: $applicationVersion"
}
if (-not $PSBoundParameters.ContainsKey('OutputDirectory')) {
    $OutputDirectory = ".artifacts/Packages/Baton-$applicationVersion-win-x64"
}
$outputDirectoryPath = [System.IO.Path]::TrimEndingDirectorySeparator([System.IO.Path]::GetFullPath($OutputDirectory, $workspaceRootPath))
if (-not $outputDirectoryPath.StartsWith($artifactRootPrefix, [System.StringComparison]::OrdinalIgnoreCase)) {
    throw '릴리스 파일은 저장소의 .artifacts 안에 만들어야 합니다.'
}
if (Test-Path -LiteralPath $outputDirectoryPath) {
    throw "폴더가 이미 있습니다. 지우거나 다른 새 경로를 지정하세요: $outputDirectoryPath"
}

$buildDirectoryPath = [System.IO.Path]::Combine($outputDirectoryPath, 'build')
$dotnetArtifactPath = [System.IO.Path]::Combine($buildDirectoryPath, 'dotnet-artifacts')

$projectPath = [System.IO.Path]::Combine($workspaceRootPath, 'Baton', 'Baton.csproj')
$publishDirectoryPath = [System.IO.Path]::Combine($buildDirectoryPath, 'publish')
$packageLicensesPath = [System.IO.Path]::Combine($buildDirectoryPath, 'PackageLicenses.txt')
$executablePath = [System.IO.Path]::Combine($outputDirectoryPath, 'Baton.exe')
# 복원과 publish에 같은 값을 써야 실제로 들어가는 패키지의 라이선스를 모은다.
$commonArguments = @('--runtime', 'win-x64', '--artifacts-path', $dotnetArtifactPath, '-p:SelfContained=true', '-p:PublishSingleFile=true')

function Invoke-Dotnet([string[]]$arguments) {
    & dotnet @arguments | Out-Host
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($arguments[0])에 실패했습니다. 종료 코드: $LASTEXITCODE"
    }
}

# 빌드에 쓴 패키지에 들어 있던 라이선스와 고지 원문을 한 파일로 모은다. 패키지를 바꿔도 목록을 따로 고치지 않는다. 같은 원문은 한 번만 넣는다.
function Write-PackageLicenses {
    $assetsPath = [System.IO.Path]::Combine($dotnetArtifactPath, 'obj', 'Baton', 'project.assets.json')
    $assets = [System.IO.File]::ReadAllText($assetsPath) | ConvertFrom-Json -AsHashtable
    $packageRootPath = @($assets.packageFolders.Keys)[0]
    $packagePaths = @($assets.libraries.Values | Where-Object { $_.type -eq 'package' } | ForEach-Object { $_.path })
    $runtimePaths = @($assets.project.frameworks.Values | ForEach-Object { $_['downloadDependencies'] } | Where-Object { $_ -and $_.name -eq 'Microsoft.NETCore.App.Runtime.win-x64' } | ForEach-Object { "$($_.name.ToLowerInvariant())/$($_.version.Trim('[', ']').Split(',')[0].Trim())" })
    if ($runtimePaths.Count -eq 0) {
        throw "Baton.exe에 포함할 .NET 런타임을 찾을 수 없습니다: $assetsPath"
    }
    $licenses = foreach ($packagePath in ($packagePaths + $runtimePaths | Sort-Object -Unique)) {
        # 다른 운영체제용 네이티브 파일은 배포하지 않는다.
        if ($packagePath -match '\.nativeassets\.(linux|macos|webassembly)/') {
            continue
        }
        Get-ChildItem -LiteralPath ([System.IO.Path]::Combine($packageRootPath, $packagePath)) -File | Where-Object { $_.Name -match '^(licen[sc]e|third-?party-?notices?)(\.|$)' } | ForEach-Object {
            [pscustomobject]@{ Name = "$packagePath/$($_.Name)"; Text = [System.IO.File]::ReadAllText($_.FullName).ReplaceLineEndings("`n").Trim() }
        }
    }
    $separator = '=' * 80
    $sections = $licenses | Group-Object -Property Text -CaseSensitive | ForEach-Object { "$separator`n$($_.Group.Name -join "`n")`n$separator`n`n$($_.Name)`n" }
    [System.IO.File]::WriteAllText($packageLicensesPath, ($sections -join "`n`n"))
}

Push-Location -LiteralPath $workspaceRootPath
try {
    $null = [System.IO.Directory]::CreateDirectory($buildDirectoryPath)
    Invoke-Dotnet (@('restore', $projectPath) + $commonArguments)
    Write-PackageLicenses
    Invoke-Dotnet (@('publish', $projectPath, '--no-restore', '--configuration', 'Release', '--output', $publishDirectoryPath, '-p:IncludeNativeLibrariesForSelfExtract=true', '-p:EnableCompressionInSingleFile=true', '-p:DebugType=embedded', "-p:PackageLicensesPath=$packageLicensesPath") + $commonArguments)
    # SkiaSharp와 HarfBuzzSharp는 네이티브 디버그 기호를 EXE 옆에 남긴다.
    $publishedNames = @(Get-ChildItem -LiteralPath $publishDirectoryPath -Force | Where-Object { $_.Extension -ne '.pdb' } | ForEach-Object Name)
    if (($publishedNames -join ', ') -ne 'Baton.exe') {
        throw "publish 결과가 단일 EXE가 아닙니다: $($publishedNames -join ', ')"
    }
    [System.IO.File]::Copy([System.IO.Path]::Combine($publishDirectoryPath, 'Baton.exe'), $executablePath, $false)
} finally {
    Pop-Location
}
Write-Output "릴리스 태그: v$applicationVersion"
Write-Output "릴리스 파일: $executablePath"
