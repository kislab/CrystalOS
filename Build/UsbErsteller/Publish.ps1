# Puts the project into the folder "GitHub-Projekt": installers, description and own sources. With -Push it also goes online,
# together with a release made from "GitHub-Release". Only the files listed here are ever published: no Windows, no installers.
param([Parameter(Mandatory)][string]$Repository,[switch]$Push)
$ErrorActionPreference='Stop'
if($Repository -notmatch '^[A-Za-z0-9-]+/[A-Za-z0-9._-]+$'){throw 'Repository: owner/name'}
$build=Split-Path $PSScriptRoot;$root=Split-Path $build;$to=Join-Path $root 'GitHub-Projekt';$release=Join-Path $root 'GitHub-Release';$plain=New-Object Text.UTF8Encoding $false
$version=([IO.File]::ReadAllText("$build\Version.json")|ConvertFrom-Json).version
New-Item -ItemType Directory $to -Force | Out-Null
Get-ChildItem -LiteralPath $to -Force | Where-Object Name -ne '.git' | Remove-Item -Recurse -Force
function Add-File($from,$place){$t=Join-Path $to $place;New-Item -ItemType Directory (Split-Path $t) -Force | Out-Null;Copy-Item -LiteralPath $from $t -Force}
& "$PSScriptRoot\Build-Installer.ps1" -Repository $Repository -Out "$to\install.ps1" | Out-Null
[IO.File]::WriteAllText("$to\README.md",[IO.File]::ReadAllText("$PSScriptRoot\README.vorlage.md").Replace('__REPO__',$Repository),$plain)
Get-ChildItem "$PSScriptRoot\Bilder\*.png" | ForEach-Object {Add-File $_.FullName "Bilder\$($_.Name)"}
$skip='^(Audit-|Test-.*debug|Prepare-StorageDrivers|.*\.before-)'
Get-ChildItem "$build\*" -Include *.ps1,Apps.json,Lean.json,Autounattend.xml -File | Where-Object Name -notmatch $skip | ForEach-Object {Add-File $_.FullName "Build\$($_.Name)"}
Get-ChildItem "$build\ModernSetup\*" -Include *.cs,*.cpp,*.h,*.ps1,*.manifest -File | ForEach-Object {Add-File $_.FullName "Build\ModernSetup\$($_.Name)"}
Get-ChildItem $PSScriptRoot -Recurse -File | Where-Object {$_.FullName -notlike '*\Bilder\*'} | ForEach-Object {Add-File $_.FullName ("Build\UsbErsteller\"+$_.FullName.Substring($PSScriptRoot.Length+1))}
Get-ChildItem "$build\Extras\*.ps1","$build\Wallpaper\*.ps1" | ForEach-Object {Add-File $_.FullName ("Build\"+$_.FullName.Substring($build.Length+1))}
Add-File "$build\Windhawk\local@crystal-os-explorer.wh.cpp" 'Build\Windhawk\local@crystal-os-explorer.wh.cpp'
[IO.File]::WriteAllText("$to\.gitattributes","* -text`n",$plain)
# Nothing personal and nothing large.
$trace=@("Users\$env:USERNAME\",$env:COMPUTERNAME,"$root\") | Where-Object {$_ -and $_.Length -gt 3}
foreach($f in Get-ChildItem -LiteralPath $to -Recurse -File | Where-Object FullName -notlike '*\.git\*'){
    if($f.Length -gt 3MB -or $f.Extension -notin '.ps1','.sh','.md','.json','.xml','.cs','.cpp','.h','.manifest','.png','.html','.js','.gitattributes'){throw "Not meant to be published: $($f.FullName)"}
    if($f.Extension -ne '.png'){$text=[IO.File]::ReadAllText($f.FullName);foreach($word in $trace){if($text.IndexOf($word,[StringComparison]::OrdinalIgnoreCase) -ge 0){throw "Personal trace '$word' in $($f.FullName)"}};if($text -match '[A-Za-z0-9._%+-]+@(gmail|outlook|gmx|web|hotmail)\.'){throw "Mail address in $($f.FullName)"}}
}
"$to`: $(@(Get-ChildItem -LiteralPath $to -Recurse -File | Where-Object FullName -notlike '*\.git\*').Count) Dateien"
if(!$Push){return}
$gh="$env:ProgramFiles\GitHub CLI\gh.exe";$git="$env:ProgramFiles\Git\cmd\git.exe"
function Start-Tool($file,[string[]]$a){$ErrorActionPreference='Continue';& $file @a;if($LASTEXITCODE){throw "$(Split-Path $file -Leaf) $($a[0]) failed ($LASTEXITCODE)"}}
$me=& $gh api user | ConvertFrom-Json;if(!$me.login){throw 'Nicht bei GitHub angemeldet.'}
if($me.login -ne $Repository.Split('/')[0]){throw "Angemeldet ist $($me.login)."}
$names=@(Get-ChildItem -LiteralPath $release -File | ForEach-Object Name | Sort-Object)
if(($names -join '|') -ne 'CrystalOS-Teile.json|CrystalOS-Teile.zip|CrystalOS-Update.json|CrystalOS-Update.zip'){throw "Unexpected files in ${release}: $names"}
foreach($n in 'Teile','Update'){if(([IO.File]::ReadAllText("$release\CrystalOS-$n.json")|ConvertFrom-Json).version -ne $version){throw 'GitHub-Release is older than Version.json. Run Build-Release.ps1 first.'}}
if(!(Test-Path "$to\.git")){Start-Tool $git @('-C',$to,'init','-q','-b','main')}
# The address GitHub offers so that nobody's real mail address becomes public.
Start-Tool $git @('-C',$to,'config','user.name',$me.login);Start-Tool $git @('-C',$to,'config','user.email',"$($me.id)+$($me.login)@users.noreply.github.com")
Start-Tool $git @('-C',$to,'add','-A')
& $git -C $to diff --cached --quiet;if($LASTEXITCODE){Start-Tool $git @('-C',$to,'commit','-q','-m',"Crystal OS $version`n`nCo-Authored-By: Claude Opus 5.6 <noreply@anthropic.com>")}
$found=& $gh repo list $me.login --limit 1000 --json nameWithOwner --jq '.[].nameWithOwner'
if($Repository -notin $found){Start-Tool $gh @('repo','create',$Repository,'--public','--description','Windows 11 im schwarz-goldenen Crystal-OS-Stil: USB-Stick erstellen unter Windows und Mac')}
if((& $git -C $to remote) -notcontains 'origin'){Start-Tool $git @('-C',$to,'remote','add','origin',"https://github.com/$Repository.git")}
Start-Tool $git @('-C',$to,'-c','credential.helper=','-c',"credential.helper=!'$($gh.Replace('\','/'))' auth git-credential",'push','-q','-u','origin','main')
Start-Tool $gh (@('release','create',"v$version",'--repo',$Repository,'--title',"Crystal OS $version",'--notes','Teile für den USB-Ersteller und das Update für vorhandene Installationen.')+@($names | ForEach-Object {Join-Path $release $_}))
"https://github.com/$Repository"
