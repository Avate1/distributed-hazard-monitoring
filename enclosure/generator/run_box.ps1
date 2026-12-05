param([string]$Step = "all")
$ErrorActionPreference = 'Stop'
$swDir = "C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS"
$refs = @("$swDir\SolidWorks.Interop.sldworks.dll", "$swDir\SolidWorks.Interop.swconst.dll")
foreach ($r in $refs) { [void][Reflection.Assembly]::LoadFrom($r) }
$src = Get-Content -Raw (Join-Path $PSScriptRoot "DhmBox.cs")
Add-Type -TypeDefinition $src -ReferencedAssemblies ($refs + "System.Core")
$out = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\cad"))   # parts and STLs are written to enclosure/cad
New-Item -ItemType Directory -Force $out | Out-Null
$b = New-Object DhmBox($out)
try {
    if ($Step -eq "diag")          { $b.Diag() }
    if ($Step -eq "docs")          { $b.ListDocs() }
    if ($Step -eq "openasm")       { $b.OpenAssembly() }
    if ($Step -eq "lidbuttons")    { $b.ModifyLidButtons() }
    if ($Step -eq "plungersleeve") { $b.ModifyPlungerForSleeve() }
    if ($Step -eq "trimasm")       { $b.TrimAssemblyPlungers() }
    if ($Step -eq "base4")         { $b.ModifyBaseRev4() }
    if ($Step -eq "lid4")          { $b.ModifyLidRev4() }
    if ($Step -eq "lid4g")         { $b.LidRev4Gussets($true) }
    if ($Step -eq "cleanbase")     { $b.CleanBase() }
    if ($Step -eq "interf")        { $b.CheckInterference() }
    if ($Step -eq "trimposts")     { $b.TrimPostsToLipLine() }
    if ($Step -eq "boltgrooves")   { $b.BoltGripGrooves() }
    if ($Step -eq "btnlabels")     { $b.EngraveButtonLabels() }
    if ($Step -eq "closemine")     { $b.CloseMine() }
    if ($Step -eq "base6")         { $b.BuildBaseV6() }
    if ($Step -eq "lid6")          { $b.BuildLidV6() }
    if ($Step -eq "dummy")         { $b.BuildDummyPcb() }
    if ($Step -eq "asm6")          { $b.BuildAssemblyV6() }
    if ($Step -eq "bolt")          { $b.BuildBolt() }
    if ($Step -eq "asmbolts")      { $b.AddBoltsToAssembly() }
    if ($Step -like "snap:*")      { $p = $Step.Substring(5).Split('|'); $b.Snap($p[0], $p[1], $p[2]) }
    if ($Step -eq "modbase")       { $b.ModifyBase() }
    if ($Step -eq "modbaserest")   { $b.ModifyBaseRest($true) }
    if ($Step -eq "modlid")        { $b.ModifyLid() }
    if ($Step -eq "modplunger")    { $b.ModifyPlunger() }
    if ($Step -like "inspect:*")   { $b.Inspect($Step.Substring(8)) }
    if ($Step -like "show:*")      { $b.Show($Step.Substring(5)) }
    if ($Step -like "testcut:*")   { $b.TestCut($Step.Substring(8)) }
    if ($Step -like "close:*")     { $b.CloseScratch($Step.Substring(6)) }
    if ($Step -in "all","base")    { $b.BuildBase() }
    if ($Step -in "all","lid")     { $b.BuildLid() }
    if ($Step -in "all","plunger") { $b.BuildPlunger() }
    if ($Step -in "all","asm")     { $b.BuildAssembly() }
} catch {
    Write-Output ("ERROR: " + $_.Exception.ToString())
    exit 1
}
