; ===== مُثبّت برنامج سيراميكا فينيسيا — النسخة الجديدة (C#/.NET) =====
; بيتبني أوتوماتيك على GitHub Actions (.github/workflows/build.yml)
; بيسطّب البرنامج في Program Files زي أي برنامج ويندوز — نفس فكرة برنامج البايثون.
#ifndef AppVer
  #define AppVer "1.0.0"
#endif
#define AppName "سيراميكا فينيسيا ERP"

[Setup]
; AppId فريد لنسخة السي شارب (مختلف عن نسخة البايثون عشان الاتنين يقعدوا جنب بعض)
AppId={{7A4C1E8B-2D93-4F17-A6E2-9C8A00000003}
AppName={#AppName}
AppVersion={#AppVer}
AppPublisher=Mohamed Hazem Nawar
AppCopyright=Copyright (C) 2026 Mohamed Hazem Nawar - All rights reserved
VersionInfoCompany=Mohamed Hazem Nawar
VersionInfoCopyright=Copyright (C) 2026 Mohamed Hazem Nawar - All rights reserved
VersionInfoProductName=Ceramica Venezia ERP (.NET)
VersionInfoDescription=Ceramica Venezia ERP - .NET Edition
; مكان ثابت باسم البرنامج — أي نسخة جديدة بتستبدل القديمة في نفس المكان (مفيش نسختين)
DefaultDirName={autopf}\Ceramica Venezia ERP
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
; اسم ثابت من غير رقم نسخة → الأدمن بينزّله من الـRelease ويحطه في فولدر التحديث على طول من غير ما يعيد تسميته
OutputBaseFilename=VeneziaErp_Setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
CloseApplications=yes
UninstallDisplayIcon={app}\VeneziaErp.exe

[InstallDelete]
; مسح ملفات النسخة القديمة قبل التحديث (قاعدة البيانات في AppData مش هنا — مش بتتمسّح أبدًا)
Type: filesandordirs; Name: "{app}\*"

[Files]
; البرنامج كامل (publish folder: VeneziaErp.exe + مكتباته + ملفات الأصناف/العملاء الأولية)
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{commondesktop}\{#AppName}"; Filename: "{app}\VeneziaErp.exe"
Name: "{group}\{#AppName}"; Filename: "{app}\VeneziaErp.exe"
; وسيط التوقيع (جهاز التوكن بس)
Name: "{group}\وسيط التوقيع (الضرائب)"; Filename: "{app}\VeneziaErp.exe"; Parameters: "--agent"

[Run]
Filename: "{app}\VeneziaErp.exe"; Description: "تشغيل البرنامج الآن"; Flags: nowait postinstall skipifsilent
; تحديث تلقائي صامت: البرنامج بيشغّل التسطيب بعلامة /AUTORELAUNCH، فنرجع نفتحه لوحده بعد التحديث
Filename: "{app}\VeneziaErp.exe"; Flags: nowait; Check: WantAutoRelaunch

[Code]
{ ===== علامة التحديث التلقائي: البرنامج بيمرّر /AUTORELAUNCH عشان نرجع نفتحه بعد التسطيب الصامت ===== }
function WantAutoRelaunch(): Boolean;
var
  i: Integer;
begin
  Result := False;
  for i := 1 to ParamCount do
    if CompareText(ParamStr(i), '/AUTORELAUNCH') = 0 then
    begin
      Result := True;
      Break;
    end;
end;
