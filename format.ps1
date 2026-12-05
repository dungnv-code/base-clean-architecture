param(
    [string]$Path = "Base code be.sln",
    [switch]$Verify
)

$formatArgs = @("format", $Path, "--verbosity", "minimal")
if ($Verify) {
    $formatArgs += "--verify-no-changes"
}

& dotnet @formatArgs
exit $LASTEXITCODE
