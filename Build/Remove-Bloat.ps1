# Removes preinstalled promotional apps and switches off advertising in Windows.
# Without parameters: whole system plus the template for new profiles (runs before the first logon).
# With -UserOnly: only the settings of the current user.
param([switch]$UserOnly,[string]$UserRoot='HKCU')
$ErrorActionPreference='Stop'
$problems=[Collections.Generic.List[string]]::new()
function Set-Number([string]$Key,[string]$Name,[int]$Value){
    & "$env:WINDIR\System32\reg.exe" add $Key /v $Name /t REG_DWORD /d $Value /f | Out-Null
    if($LASTEXITCODE -ne 0){$problems.Add("$Key\$Name")}
}
function Disable-UserAds([string]$Root){
    $cv="$Root\Software\Microsoft\Windows\CurrentVersion"
    # Suggested apps, tips and advertising in the start menu, lock screen and Settings.
    foreach($name in 'ContentDeliveryAllowed','OemPreInstalledAppsEnabled','PreInstalledAppsEnabled','PreInstalledAppsEverEnabled',
        'SilentInstalledAppsEnabled','SoftLandingEnabled','SystemPaneSuggestionsEnabled','RotatingLockScreenOverlayEnabled',
        'SubscribedContent-310093Enabled','SubscribedContent-314559Enabled','SubscribedContent-338387Enabled','SubscribedContent-338388Enabled',
        'SubscribedContent-338389Enabled','SubscribedContent-338393Enabled','SubscribedContent-353694Enabled','SubscribedContent-353696Enabled',
        'SubscribedContent-353698Enabled'){Set-Number "$cv\ContentDeliveryManager" $name 0}
    Set-Number "$cv\AdvertisingInfo" 'Enabled' 0
    Set-Number "$cv\Privacy" 'TailoredExperiencesWithDiagnosticDataEnabled' 0
    Set-Number "$cv\UserProfileEngagement" 'ScoobeSystemSettingEnabled' 0
    Set-Number "$cv\Explorer\Advanced" 'ShowSyncProviderNotifications' 0
    Set-Number "$cv\Explorer\Advanced" 'Start_IrisRecommendations' 0
    Set-Number "$cv\Explorer\Advanced" 'Start_AccountNotifications' 0
    # Search shows results from this PC only.
    Set-Number "$cv\Search" 'BingSearchEnabled' 0
    Set-Number "$cv\SearchSettings" 'IsDynamicSearchBoxEnabled' 0
    Set-Number "$Root\Software\Policies\Microsoft\Windows\Explorer" 'DisableSearchBoxSuggestions' 1
    Set-Number "$Root\Software\Policies\Microsoft\Windows\WindowsCopilot" 'TurnOffWindowsCopilot' 1
    # Without the Game Bar app, games would otherwise ask for it at every start.
    Set-Number "$cv\GameDVR" 'AppCaptureEnabled' 0
    Set-Number "$Root\System\GameConfigStore" 'GameDVR_Enabled' 0
}
if($UserOnly){
    Disable-UserAds $UserRoot
    if($problems.Count){Write-Warning ('Nicht gesetzt: '+($problems -join ', '))}
    return
}
# The Store, Photos, Calculator, Notepad, Paint, Snipping Tool, Camera, Media Player, Terminal, Phone Link,
# codecs, GetHelp (used by the troubleshooters) and the Xbox sign-in (used by games) stay.
$remove=@(
    'Clipchamp.Clipchamp','Microsoft.BingNews','Microsoft.BingWeather','Microsoft.BingSearch','Microsoft.Copilot',
    'Microsoft.MicrosoftSolitaireCollection','Microsoft.MicrosoftOfficeHub','Microsoft.OutlookForWindows','Microsoft.PowerAutomateDesktop',
    'Microsoft.Todos','Microsoft.Windows.DevHome','Microsoft.WindowsFeedbackHub','Microsoft.WindowsMaps','Microsoft.People',
    'Microsoft.GamingApp','Microsoft.XboxApp','Microsoft.XboxGamingOverlay','Microsoft.XboxSpeechToTextOverlay',
    'MicrosoftCorporationII.MicrosoftFamily','MicrosoftWindows.Client.WebExperience','MSTeams','MicrosoftTeams',
    '*TikTok*','*Instagram*','*Facebook*','*CandyCrush*','*Spotify*','*Disney*','*Netflix*','*LinkedIn*')
function Test-Unwanted([string]$Name){foreach($pattern in $remove){if($Name -like $pattern){return $true}};return $false}
$removed=0
foreach($package in @(Get-AppxProvisionedPackage -Online | Where-Object {Test-Unwanted $_.DisplayName})){
    try{Remove-AppxProvisionedPackage -Online -PackageName $package.PackageName | Out-Null;$removed++}
    catch{$problems.Add("App $($package.DisplayName): $($_.Exception.Message)")}
}
foreach($package in @(Get-AppxPackage -AllUsers | Where-Object {Test-Unwanted $_.Name})){
    try{Remove-AppxPackage -Package $package.PackageFullName -AllUsers;$removed++}
    catch{$problems.Add("App $($package.Name): $($_.Exception.Message)")}
}
Write-Output "Entfernte Pakete: $removed"
$policies='HKLM\SOFTWARE\Policies\Microsoft'
Set-Number "$policies\Windows\CloudContent" 'DisableWindowsConsumerFeatures' 1
Set-Number "$policies\Windows\CloudContent" 'DisableSoftLanding' 1
Set-Number "$policies\Windows\CloudContent" 'DisableConsumerAccountStateContent' 1
Set-Number "$policies\Windows\AdvertisingInfo" 'DisabledByGroupPolicy' 1
Set-Number "$policies\Windows\GameDVR" 'AllowGameDVR' 0
Set-Number "$policies\Dsh" 'AllowNewsAndInterests' 0
foreach($name in 'HideFirstRunExperience'){Set-Number "$policies\Edge" $name 1}
foreach($name in 'ShowRecommendationsEnabled','PersonalizationReportingEnabled','EdgeShoppingAssistantEnabled','NewTabPageContentEnabled','SpotlightExperiencesAndRecommendationsEnabled'){Set-Number "$policies\Edge" $name 0}
# Windows would download the new Outlook and Dev Home again after the first logon.
foreach($name in 'OutlookUpdate','DevHomeUpdate'){
    $task="HKLM:\SOFTWARE\Microsoft\WindowsUpdate\Orchestrator\UScheduler_Oobe\$name"
    if(Test-Path -LiteralPath $task){try{Remove-Item -LiteralPath $task -Recurse -Force}catch{Write-Warning "$name bleibt: $($_.Exception.Message)"}}
}
# New accounts copy this template, so no user ever sees the advertising.
$template=Join-Path $env:SystemDrive 'Users\Default\NTUSER.DAT'
$mount='HKU\CrystalDefault'
& "$env:WINDIR\System32\reg.exe" load $mount $template | Out-Null
if($LASTEXITCODE -ne 0){$problems.Add('Vorlage für neue Benutzer')}
else{
    try{Disable-UserAds $mount}
    finally{
        [GC]::Collect()
        & "$env:WINDIR\System32\reg.exe" unload $mount | Out-Null
        if($LASTEXITCODE -ne 0){Start-Sleep 2; & "$env:WINDIR\System32\reg.exe" unload $mount | Out-Null; if($LASTEXITCODE -ne 0){$problems.Add('Vorlage entladen')}}
    }
}
if($problems.Count){throw ('Nicht alles wurde entfernt oder abgeschaltet: '+($problems -join '; '))}
Write-Output 'Werbung abgeschaltet, vorinstallierte Werbe-Apps entfernt.'
