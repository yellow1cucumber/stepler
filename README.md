<img src="src/Stepler.App/Assets/stepler.png" width="96" alt="">

# Stepler

Пакетное переименование файлов и замена текста в `txt`, `docx` и `xlsx` для Windows.
Все изменения сначала показываются в предпросмотре, а на диск попадают только по кнопке «Применить». Любой запуск можно отменить.

![Шаги и предпросмотр](src/Stepler.App/Assets/help/assets/06-result.png)

## Скачать

Последняя сборка — на странице [Releases](https://github.com/yellow1cucumber/stepler/releases).
- `Stepler-<версия>-setup.exe` — установщик. Права администратора не нужны, можно создать ярлыки на рабочем столе и в меню «Пуск».
- `Stepler-<версия>-win-x64.zip` — без установки: распакуйте и запустите `Stepler.App.exe`.

Нужна Windows 10/11 x64, ставить .NET не нужно. Подробно о работе — в [руководстве пользователя](docs/USER_GUIDE.md).
Сборка не подписана, поэтому при первом запуске SmartScreen может показать предупреждение.

## Что умеет

- Меняет имена файлов и папок: замена, таблица соответствий, регистр, шаблон.
- Заменяет и удаляет текст в `txt`, коде, `json`, `docx` и `xlsx` и не ломает структуру документа.
- Правила задаются шагами, графом, через YAML или с помощью агента [OpenCode](https://opencode.ai).
- Перед применением показывает предпросмотр «Было → Стало» с конфликтами и ошибками, после применения позволяет откатить изменения.
- Проверяет регулярные выражения на тестовом тексте.
- Запоминает папку по умолчанию и историю папок. Есть светлая и тёмная тема, семь цветовых схем и три плотности интерфейса.

Справка встроена в программу: режим «Справка» в полосе слева.

## Сборка из исходников

Нужен [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
dotnet build Stepler.slnx
dotnet test tests/Stepler.Tests
dotnet publish src/Stepler.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish
# установщик (нужен Inno Setup 6), появится в artifacts\installer
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" /DAppVersion=0.1 installer\stepler.iss
```

Стек: Avalonia 11, CommunityToolkit.Mvvm, DocumentFormat.OpenXml, Nodify, AvaloniaEdit, xUnit.

## Лицензия

[MIT](LICENSE)
