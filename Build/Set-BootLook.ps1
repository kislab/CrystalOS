# Hides the maker logo (16000067) and the white loading circle (16000069, and 26000041 = quietboot of the Windows entry) in a boot store file of the setup medium.
# Works on the file only, with the offline registry library of Windows: no administrator rights, no change to this PC.
param([Parameter(Mandatory)][string[]]$Store,[switch]$TestOnly)
$ErrorActionPreference='Stop'
if(!('CrystalBootStore' -as [type])){Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
public static class CrystalBootStore {
    const string Lib="offreg.dll",Global="Objects\\{7ea2e1ac-2e61-4728-aaa3-896d9d0a9f0e}\\Elements",Loader="Objects\\{7619dcc9-fafe-11d9-b411-000476eba25f}\\Elements";
    static string Place(string element){return element.StartsWith("2")?Loader:Global;}
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int OROpenHive(string file,out IntPtr hive);
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int ORSaveHive(IntPtr hive,string file,int major,int minor);
    [DllImport(Lib)] static extern int ORCloseHive(IntPtr hive);
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int OROpenKey(IntPtr key,string name,out IntPtr result);
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int ORCreateKey(IntPtr key,string name,string cls,int options,IntPtr security,out IntPtr result,out int disposition);
    [DllImport(Lib)] static extern int ORCloseKey(IntPtr key);
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int ORSetValue(IntPtr key,string name,int type,byte[] data,int size);
    [DllImport(Lib,CharSet=CharSet.Unicode)] static extern int ORGetValue(IntPtr key,string sub,string name,out int type,byte[] data,ref int size);
    static void Check(int code,string what){if(code!=0)throw new Win32Exception(code,what+": "+new Win32Exception(code).Message);}
    public static bool Has(string file,string element){
        IntPtr hive;Check(OROpenHive(file,out hive),"open");
        try{int type,size=8;var data=new byte[8];return ORGetValue(hive,Place(element)+"\\"+element,"Element",out type,data,ref size)==0&&type==3&&size==1&&data[0]==1;}finally{ORCloseHive(hive);}
    }
    public static void Set(string file,string target,string[] elements){
        IntPtr hive,parent,key;int state;Check(OROpenHive(file,out hive),"open");
        try{
            foreach(string element in elements){
                Check(OROpenKey(hive,Place(element),out parent),"entry for "+element);
                Check(ORCreateKey(parent,element,null,0,IntPtr.Zero,out key,out state),"create "+element);
                Check(ORSetValue(key,"Element",3,new byte[]{1},1),"value "+element);ORCloseKey(key);ORCloseKey(parent);
            }
            Check(ORSaveHive(hive,target,5,1),"save");
        }finally{ORCloseHive(hive);}
    }
}
'@}
$elements='16000067','16000069','26000041'
foreach($file in $Store){
    $file=(Resolve-Path -LiteralPath $file).ProviderPath
    if(!$TestOnly -and @($elements | Where-Object {![CrystalBootStore]::Has($file,$_)}).Count){
        $new="$file.crystal"
        if(Test-Path -LiteralPath $new){Remove-Item -LiteralPath $new -Force}
        [CrystalBootStore]::Set($file,$new,$elements)
        (Get-Item -LiteralPath $file).IsReadOnly=$false
        Move-Item -LiteralPath $new -Destination $file -Force
    }
    foreach($element in $elements){if(![CrystalBootStore]::Has($file,$element)){throw "Startbild der ISO nicht angepasst: $file ($element)"}}
    Write-Output "Startbild ohne Logo und weißen Ladekreis: $file"
}
