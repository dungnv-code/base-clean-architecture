param(
    [string]$Token = $env:SONAR_TOKEN,
    [string]$HostUrl = "https://sonarcloud.io",
    [string]$Organization = $env:SONAR_ORGANIZATION,
    [string]$ProjectKey = "basebe",
    [string]$Solution = "Base code be.sln",
    [string]$ResultsDirectory = "TestResults"
)

$ErrorActionPreference = "Stop"

if (-not $Token) {
    Write-Error "Thieu token. Truyen -Token hoac dat bien moi truong SONAR_TOKEN."
}

if (-not $Organization) {
    Write-Error "Thieu organization (SonarCloud). Truyen -Organization hoac dat bien moi truong SONAR_ORGANIZATION."
}

if (-not (Get-Command java -ErrorAction SilentlyContinue)) {
    $candidates = @()
    if ($env:JAVA_HOME) { $candidates += (Join-Path $env:JAVA_HOME 'bin\java.exe') }
    $userJdks = Join-Path $env:USERPROFILE '.jdks'
    if (Test-Path $userJdks) {
        $candidates += Get-ChildItem $userJdks -Recurse -Filter 'java.exe' -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -like '*\bin\java.exe' } |
            Sort-Object FullName -Descending |
            Select-Object -ExpandProperty FullName
    }
    $found = $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
    if ($found) {
        $javaBin = Split-Path $found -Parent
        $env:JAVA_HOME = Split-Path $javaBin -Parent
        $env:Path = $javaBin + ';' + $env:Path
        Write-Host "Dung Java: $($env:JAVA_HOME)"
    }
    else {
        Write-Warning "Khong tim thay Java. SonarScanner (.NET) can JRE 17 tro len de chay."
    }
}

$installed = (& dotnet tool list --global) -match "dotnet-sonarscanner"
if (-not $installed) {
    Write-Host "Chua co dotnet-sonarscanner, dang cai dat..."
    & dotnet tool install --global dotnet-sonarscanner
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

& dotnet sonarscanner begin "/k:$ProjectKey" "/o:$Organization" "/d:sonar.host.url=$HostUrl" "/d:sonar.token=$Token" `
    "/d:sonar.exclusions=**/bin/**,**/obj/**,**/Migrations/**,**/*.Designer.cs,**/Logs/**,**/wwwroot/**,**/coverage-report/**,**/TestResults/**","**/Tests/**" `
    "/d:sonar.coverage.exclusions=**/Migrations/**,**/*.Designer.cs,**/Tests/**,**/Program.cs,**/DependencyInjection.cs" `
    "/d:sonar.cs.cobertura.reportsPaths=$ResultsDirectory/**/coverage.cobertura.xml"
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

& dotnet build $Solution
if ($LASTEXITCODE -ne 0) {
    & dotnet sonarscanner end "/d:sonar.token=$Token"
    exit $LASTEXITCODE
}

# Chay unit test + thu coverage (coverlet -> cobertura) de SonarCloud doc duoc.
if (Test-Path $ResultsDirectory) {
    Remove-Item -Recurse -Force $ResultsDirectory
}

& dotnet test $Solution --no-build --collect:"XPlat Code Coverage" --results-directory $ResultsDirectory
if ($LASTEXITCODE -ne 0) {
    Write-Error "Unit test that bai, dung phan tich SonarCloud."
    & dotnet sonarscanner end "/d:sonar.token=$Token"
    exit $LASTEXITCODE
}

& dotnet sonarscanner end "/d:sonar.token=$Token"
exit $LASTEXITCODE
