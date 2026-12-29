param(
    [string]$OpenXmlAssembly
)

$ErrorActionPreference = 'Stop'
$hostDirectory = Join-Path $PSScriptRoot 'Host'
$bin = Join-Path $hostDirectory 'bin'
foreach ($test in 'host', 'ribbon', 'color', 'unlock-chooser', 'com-abi', 'localization') {
    & (Join-Path $hostDirectory "test-$test.ps1")
}
# All of these tests use in-memory PowerPoint objects or the shared data model.
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
foreach ($test in 'Host/PageObjectTests', 'Shared/ShaderComponentTests', 'Shared/ShaderPayloadTests') {
    $name = Split-Path $test -Leaf
    $output = Join-Path $bin "$name.exe"
    & $compiler /nologo /codepage:65001 /target:exe /platform:x64 "/out:$output" "/reference:$bin\PptEase.Host.dll" /reference:System.dll /reference:System.Core.dll /reference:System.Web.Extensions.dll (Join-Path $PSScriptRoot "$test.cs")
    if ($LASTEXITCODE) { throw "$name build failed" }
    & $output
    if ($LASTEXITCODE) { throw "$name failed" }
}

# An optional Open XML SDK 2.x assembly provides Office schema validation.
if ($OpenXmlAssembly) {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path $OpenXmlAssembly).Path)
    [void][Reflection.Assembly]::LoadFrom((Join-Path $bin 'PptEase.Host.dll'))
    [void][Reflection.Assembly]::LoadFrom((Join-Path $bin 'PptEase.Ribbon.Tests.exe'))
    $addin = [PptEase.Host.Connect]::new()
    $validator = [DocumentFormat.OpenXml.Validation.OpenXmlValidator]::new([DocumentFormat.OpenXml.FileFormatVersions]::Office2010)
    $fixture = [FakeApp]::new()
    $addin.GetType().GetField('app', [Reflection.BindingFlags]'NonPublic,Instance').SetValue($addin, $fixture)
    foreach ($index in 1..105) {
        $shape = [FakeShape]::new()
        $shape.Id = $index
        $shape.Name = "Object $index"
        $shape.Locked = -1
        $shape.Visible = 0
        $fixture.ActiveWindow.View.Slide.Shapes.Items.Add($shape)
    }
    foreach ($language in 'zh-CN', 'en') {
        [PptEase.Localization.L]::SetLanguage([string]$language)
        $markup = $addin.GetCustomUI('Microsoft.PowerPoint.Presentation')
        $parts = @(
            [DocumentFormat.OpenXml.Office2010.CustomUI.CustomUI]::new($markup)
            [DocumentFormat.OpenXml.Office2010.CustomUI.MenuRoot]::new($addin.GetHiddenMenu($null))
            [DocumentFormat.OpenXml.Office2010.CustomUI.MenuRoot]::new($addin.GetLockedMenu($null))
        )
        foreach ($part in $parts) {
            $errors = @($validator.Validate($part))
            if ($errors.Count) { throw ($errors.Description -join [Environment]::NewLine) }
        }
        Write-Output "PASS $language Office Ribbon and dynamic object menu schemas."
    }
}
