; Установщик Stepler. Сборка (после dotnet publish ... -o publish):
;   & "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.1 installer\stepler.iss
; Результат: artifacts\installer\Stepler-<версия>-setup.exe

#ifndef AppVersion
  #define AppVersion "0.1"
#endif

[Setup]
AppId={{7B4D2E61-3C8A-4F5B-9E1D-5A6C2B8F0E47}
AppName=Stepler
AppVersion={#AppVersion}
AppPublisher=yellow1cucumber
AppPublisherURL=https://github.com/yellow1cucumber/stepler
AppSupportURL=https://github.com/yellow1cucumber/stepler/issues
DefaultDirName={autopf}\Stepler
DefaultGroupName=Stepler
DisableProgramGroupPage=yes
; По умолчанию ставится без прав администратора; в диалоге можно выбрать «для всех пользователей».
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir=..\artifacts\installer
OutputBaseFilename=Stepler-{#AppVersion}-setup
UninstallDisplayIcon={app}\Stepler.App.exe
UninstallDisplayName=Stepler
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
SetupIconFile=../src/Stepler.App/Assets/stepler.ico
LicenseFile=..\LICENSE

[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"

[Tasks]
Name: "desktopicon"; Description: "Ярлык на рабочем столе"; GroupDescription: "Ярлыки:"
Name: "startmenuicon"; Description: "Ярлык в меню «Пуск»"; GroupDescription: "Ярлыки:"

[Files]
Source: "..\publish\Stepler.App.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\Stepler"; Filename: "{app}\Stepler.App.exe"; Tasks: startmenuicon
Name: "{autodesktop}\Stepler"; Filename: "{app}\Stepler.App.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Stepler.App.exe"; Description: "Запустить Stepler"; Flags: nowait postinstall skipifsilent
