# Returns 'Blank' or 'Set' for a local account. Windows refuses a sign-in with a blank password by policy
# (1327) only after it has recognised the password as correct; a wrong password gives 1326.
param([Parameter(Mandatory)][string]$Name)
$ErrorActionPreference='Stop'
Add-Type -Namespace CrystalOS -Name Logon -MemberDefinition @'
[DllImport("advapi32.dll",CharSet=CharSet.Unicode,SetLastError=true)] public static extern bool LogonUser(string user,string domain,string password,int type,int provider,out IntPtr token);
[DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr handle);
'@
$token=[IntPtr]::Zero
$accepted=[CrystalOS.Logon]::LogonUser($Name,'.','',3,0,[ref]$token)
$code=[Runtime.InteropServices.Marshal]::GetLastWin32Error()
if($accepted){[void][CrystalOS.Logon]::CloseHandle($token);return 'Blank'}
if($code -eq 1327){return 'Blank'}
if($code -eq 1326){return 'Set'}
throw "Passwortstatus konnte nicht ermittelt werden (Fehler $code)."
