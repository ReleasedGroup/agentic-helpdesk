param(
  [ValidateSet('win-x64','win-arm64')]
  [string]$Runtime = 'win-x64',
  [string]$Configuration = 'Release',
  [string]$Version = ''
)

$ErrorActionPreference = 'Stop'

function Ensure-WixCli {
  if (-not (Get-Command wix -ErrorAction SilentlyContinue)) {
    Write-Host 'Installing WiX v4 dotnet tool...'
    dotnet tool install --global wix --version 4.* | Out-Null
    $env:PATH = "$env:PATH;${env:USERPROFILE}\.dotnet\tools"
  }
  wix --version | Out-Null
}

function New-IdFrom-Path {
  param([string]$Prefix, [string]$Path)
  # Produce stable, WiX-safe identifiers from a relative path
  $sanitized = ($Path -replace '[^A-Za-z0-9_.-]', '_')
  if (-not ($sanitized -match '^[A-Za-z_]')) { $sanitized = "X_$sanitized" }
  $sha1 = [System.Security.Cryptography.SHA1]::Create()
  try {
    $hashBytes = $sha1.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Path))
    $hash = [System.BitConverter]::ToString($hashBytes).Replace('-', '').Substring(0, 10)
  } finally {
    $sha1.Dispose()
  }
  return "$Prefix${sanitized}_$hash"
}

function New-FilesWxs {
  param(
    [Parameter(Mandatory=$true)][string]$PublishDir,
    [Parameter(Mandatory=$true)][string]$OutFile
  )

  Write-Host "Generating WiX fragment from '$PublishDir' ..."

  # Prepare XML document for WiX v4
  $ns = 'http://wixtoolset.org/schemas/v4/wxs'
  $xml = New-Object System.Xml.XmlDocument
  $xml.AppendChild($xml.CreateXmlDeclaration('1.0', 'utf-8', $null)) | Out-Null
  $wix = $xml.CreateElement('Wix')
  $null = $wix.SetAttribute('xmlns', $ns)
  $xml.AppendChild($wix) | Out-Null

  # Directory layout fragment
  $fragDir = $xml.CreateElement('Fragment', $ns)
  $wix.AppendChild($fragDir) | Out-Null
  $dirRef = $xml.CreateElement('DirectoryRef', $ns)
  $null = $dirRef.SetAttribute('Id', 'INSTALLFOLDER')
  $fragDir.AppendChild($dirRef) | Out-Null

  # Component group fragment
  $fragGroup = $xml.CreateElement('Fragment', $ns)
  $wix.AppendChild($fragGroup) | Out-Null
  $compGroup = $xml.CreateElement('ComponentGroup', $ns)
  $null = $compGroup.SetAttribute('Id', 'AppFiles')
  $fragGroup.AppendChild($compGroup) | Out-Null

  # Map of relative directory -> Directory XmlElement
  $dirNodes = @{}
  $dirNodes[''] = $dirRef

  function Ensure-DirectoryNode([string]$relDir) {
    if ($null -ne $dirNodes[$relDir]) { return $dirNodes[$relDir] }
    $parts = @()
    if ($relDir) { $parts = $relDir -split '[\\/]' }
    $currentRel = ''
    $currentNode = $dirRef
    foreach ($p in $parts) {
      $currentRel = if ($currentRel) { "$currentRel/$p" } else { "$p" }
      if ($null -eq $dirNodes[$currentRel]) {
        $dirEl = $xml.CreateElement('Directory', $ns)
        $null = $dirEl.SetAttribute('Id', (New-IdFrom-Path -Prefix 'DIR_' -Path $currentRel))
        $null = $dirEl.SetAttribute('Name', $p)
        $currentNode.AppendChild($dirEl) | Out-Null
        $dirNodes[$currentRel] = $dirEl
        $currentNode = $dirEl
      } else {
        $currentNode = $dirNodes[$currentRel]
      }
    }
    return $currentNode
  }

  # Enumerate files and emit components
  $files = Get-ChildItem -File -Recurse -Path $PublishDir | Sort-Object FullName
  foreach ($f in $files) {
    $rel = [System.IO.Path]::GetRelativePath($PublishDir, $f.FullName)
    $relDir = [System.IO.Path]::GetDirectoryName($rel)
    if (-not $relDir) { $relDir = '' }
    $dirNode = Ensure-DirectoryNode $relDir

    $compId = New-IdFrom-Path -Prefix 'cmp_' -Path $rel
    $fileId = New-IdFrom-Path -Prefix 'fil_' -Path $rel

    $compEl = $xml.CreateElement('Component', $ns)
    $null = $compEl.SetAttribute('Id', $compId)
    $null = $compEl.SetAttribute('Guid', '*')

    $fileEl = $xml.CreateElement('File', $ns)
    $null = $fileEl.SetAttribute('Id', $fileId)
    # WiX prefers backslashes in Source; ensure stable Windows-style path
    $relWin = $rel -replace '/', '\\'
    # Escape the '$' so PowerShell does not treat $(var.PublishDir) as a subexpression
    $null = $fileEl.SetAttribute('Source', "`$(var.PublishDir)\\$relWin")
    $null = $fileEl.SetAttribute('KeyPath', 'yes')

    $compEl.AppendChild($fileEl) | Out-Null
    $dirNode.AppendChild($compEl) | Out-Null

    $compRef = $xml.CreateElement('ComponentRef', $ns)
    $null = $compRef.SetAttribute('Id', $compId)
    $compGroup.AppendChild($compRef) | Out-Null
  }

  $xml.Save($OutFile)
  Write-Host "Wrote WiX fragment: $OutFile"
}

function Get-ProductVersion {
  param([string]$Fallback)
  if ($env:GITHUB_REF_NAME -and $env:GITHUB_REF_NAME.StartsWith('v')) { return $env:GITHUB_REF_NAME.TrimStart('v') }
  if ($Fallback) { return $Fallback }
  return '0.1.0'
}

$rid = $Runtime
$arch = if ($rid -eq 'win-arm64') { 'arm64' } else { 'x64' }
$root = Resolve-Path "$PSScriptRoot/../.." | Select-Object -ExpandProperty Path
$serverProj = Join-Path $root 'src/Server/Helpdesk.Server.csproj'
if (-not (Test-Path $serverProj)) { throw "Project not found: $serverProj" }

$outRoot = Join-Path $root 'artifacts/publish'
New-Item -ItemType Directory -Force -Path $outRoot | Out-Null
$publishDir = Join-Path $outRoot $rid

Write-Host "Publishing server for $rid ..."
dotnet publish $serverProj -c $Configuration -r $rid --self-contained true /p:PublishSingleFile=true /p:IncludeAllContentForSelfExtract=true /p:EnableCompressionInSingleFile=true -o $publishDir

Ensure-WixCli

$version = Get-ProductVersion -Fallback $Version
$msiName = "helpdesk-server-${version}-${rid}.msi"
$msiPath = Join-Path (Join-Path $root 'artifacts/msi') $msiName
New-Item -ItemType Directory -Force -Path (Split-Path $msiPath) | Out-Null

Push-Location $PSScriptRoot
try {
  $harvestFile = Join-Path $PSScriptRoot 'Files.wxs'
  if (Test-Path $harvestFile) { Remove-Item $harvestFile -Force }

  Write-Host 'Harvesting published directory into WiX fragment (PowerShell generator)...'
  New-FilesWxs -PublishDir $publishDir -OutFile $harvestFile

  Write-Host 'Building MSI with WiX...'
  wix build Product.wxs Files.wxs -arch $arch -d ProductVersion=$version -d PublishDir="$publishDir" -o $msiPath
  Write-Host "MSI created: $msiPath"
}
finally {
  Pop-Location
}
