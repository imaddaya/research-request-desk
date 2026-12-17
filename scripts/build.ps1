$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
Push-Location (Join-Path $taskRoot 'frontend')
try {
    npm.cmd ci --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw 'Dependency installation failed.' }
    npm.cmd test
    if ($LASTEXITCODE -ne 0) { throw 'Frontend tests failed.' }
    npm.cmd run build
    if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }
} finally { Pop-Location }
$taskWebRoot = Join-Path $taskRoot 'backend/wwwroot'
New-Item -ItemType Directory -Path $taskWebRoot -Force | Out-Null
Copy-Item -Path (Join-Path $taskRoot 'frontend/dist/research-desk/browser/*') -Destination $taskWebRoot -Recurse -Force
dotnet build (Join-Path $taskRoot 'backend/ResearchDesk.csproj') -c Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Backend build failed.' }
