using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Stepler.App;

[assembly: AvaloniaTestApplication(typeof(Stepler.Tests.TestAppBuilder))]

namespace Stepler.Tests;

public sealed class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp()
        // Настоящая отрисовка Skia и шрифт Inter, как в приложении: замеры текста и снимки экрана правдивы.
        => AppBuilder.Configure<Stepler.App.App>()
            .UseSkia()
            .WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}
