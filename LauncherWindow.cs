using System.Text.Json;
using Microsoft.UI.Windowing;

namespace Vitrola;

/// <summary>Primeira janela: procura uma versão nova, instala se houver e então abre o app.</summary>
public class LauncherWindow : Window
{
    private const string Updated = "--atualizado";
    private const int W = 400, H = 440;

    private static readonly Color Back = Color.FromArgb("#141210"), Text = Color.FromArgb("#F4EFE8"),
        Muted = Color.FromArgb("#B8ADA0"), Amber = Color.FromArgb("#FFB03A");

    private readonly CancellationTokenSource _closed = new();
    private readonly CancellationTokenSource _skip = new();
    private readonly Ring _ring = new();
    private readonly GraphicsView _ringView, _record;
    private readonly Label _status, _detail;
    private readonly Button _skipButton;

    public LauncherWindow()
    {
        Title = "Vitrola";
        Width = W;
        Height = H;

        _ringView = new GraphicsView { Drawable = _ring, WidthRequest = 212, HeightRequest = 212 };
        _record = new GraphicsView { Drawable = new Record(), WidthRequest = 184, HeightRequest = 184, HorizontalOptions = LayoutOptions.Center, VerticalOptions = LayoutOptions.Center };
        _status = new Label { Text = "Procurando atualizações…", TextColor = Text, FontSize = 15, HorizontalTextAlignment = TextAlignment.Center };
        _detail = new Label { Text = $"Versão {Updater.Current}", TextColor = Muted, FontSize = 13, HorizontalTextAlignment = TextAlignment.Center };
        _skipButton = new Button
        {
            Text = "Agora não", TextColor = Muted, BackgroundColor = Colors.Transparent, BorderWidth = 0, FontSize = 13,
            HorizontalOptions = LayoutOptions.Center, Opacity = 0, IsEnabled = false,
        };
        _skipButton.Clicked += (_, _) => _skip.Cancel();

        var page = new ContentPage
        {
            BackgroundColor = Back,
            Content = new VerticalStackLayout
            {
                VerticalOptions = LayoutOptions.Center,
                Spacing = 6,
                Children =
                {
                    new Grid { HorizontalOptions = LayoutOptions.Center, Children = { _ringView, _record } },
                    new Label { Text = "Vitrola", TextColor = Text, FontSize = 30, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, Margin = new Thickness(0, 12, 0, 4) },
                    _status, _detail, _skipButton,
                },
            },
        };
        page.Loaded += OnLoaded;
        Page = page;
        Activated += OnFirstActivated;
        Destroying += (_, _) => _closed.Cancel();
    }

    private async void OnLoaded(object? sender, EventArgs e)
    {
        ((ContentPage)sender!).Loaded -= OnLoaded;
        new Animation(v => _record.Rotation = v, 0, 360).Commit(_record, "giro", length: 2600, repeat: () => true);

        var minimum = Task.Delay(1100); // menos que isso, a janela só pisca
        try { await UpdateAsync(); }
        catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException
                                       or OperationCanceledException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            // Sem internet, GitHub fora do ar ou "Agora não": abre a versão instalada.
            System.Diagnostics.Debug.WriteLine(ex);
        }
        await minimum;
        if (_closed.IsCancellationRequested) return;

        _record.AbortAnimation("giro");
        Application.Current!.OpenWindow(new MainWindow());
        Application.Current.CloseWindow(this);
    }

    private async Task UpdateAsync()
    {
        var args = Environment.GetCommandLineArgs().Skip(1).ToArray();
        // Recém-atualizado não procura de novo: um release com a versão errada não vira um ciclo sem fim.
        if (!Updater.IsInstalled || args.Contains(Updated)) { _status.Text = "Abrindo…"; return; }

        if (await Updater.FindAsync(_closed.Token) is not { } release) { _status.Text = "Tudo atualizado"; return; }

        _status.Text = $"Baixando a versão {release.Version}";
        _skipButton.IsEnabled = true;
        _ = _skipButton.FadeToAsync(1);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_closed.Token, _skip.Token);
        var installer = await Updater.DownloadAsync(release, ShowProgress, cancel.Token);

        _skipButton.IsEnabled = false;
        _skipButton.Opacity = 0;
        _status.Text = $"Instalando a versão {release.Version}";
        _detail.Text = Updater.IsAllUsersInstall ? "Se o Windows pedir permissão, escolha Sim. É a última vez." : "O Vitrola reabre ao terminar.";
        if (await Updater.InstallAsync(installer, args.Contains("--tela-cheia") ? Updated + " --tela-cheia" : Updated, ShowProgress))
            Environment.Exit(0);

        _status.Text = "A atualização não foi instalada";
        _detail.Text = "Abrindo a versão atual…";
        await Task.Delay(1500);
    }

    private void ShowProgress(double value)
    {
        _detail.Text = $"{value:P0}";
        _ring.Value = (float)value;
        _ringView.Invalidate();
    }

    /// <summary>Janela pequena, sem botões nem redimensionamento, no centro da tela.</summary>
    private void OnFirstActivated(object? sender, EventArgs e)
    {
        Activated -= OnFirstActivated;
        if (Handler?.PlatformView is not Microsoft.UI.Xaml.Window { AppWindow: { } window } native) return;
        native.ExtendsContentIntoTitleBar = false;
        if (window.Presenter is OverlappedPresenter p)
        {
            p.SetBorderAndTitleBar(true, false);
            p.IsResizable = p.IsMaximizable = false;
        }
        var scale = native.Content.XamlRoot.RasterizationScale;
        var area = DisplayArea.GetFromWindowId(window.Id, DisplayAreaFallback.Nearest).WorkArea;
        int w = (int)(W * scale), h = (int)(H * scale);
        window.MoveAndResize(new(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
    }

    /// <summary>Anel de progresso em volta do disco.</summary>
    private sealed class Ring : IDrawable
    {
        public float Value;

        public void Draw(ICanvas canvas, RectF r)
        {
            r = r.Inflate(-4, -4);
            canvas.StrokeSize = 4;
            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeColor = Color.FromArgb("#28241F");
            canvas.DrawEllipse(r);
            if (Value <= 0) return;
            canvas.StrokeColor = Amber;
            if (Value >= 0.999f) canvas.DrawEllipse(r);
            else canvas.DrawArc(r, 90, 90 - 360 * Value, true, false);
        }
    }

    /// <summary>Disco de vinil; os reflexos e a marca do rótulo deixam o giro visível.</summary>
    private sealed class Record : IDrawable
    {
        public void Draw(ICanvas canvas, RectF r)
        {
            float x = r.Center.X, y = r.Center.Y, radius = r.Width / 2 - 1;
            canvas.FillColor = Color.FromArgb("#0A0908");
            canvas.FillCircle(x, y, radius);
            canvas.StrokeSize = 1;
            canvas.StrokeColor = Color.FromArgb("#26221D");
            for (var g = radius - 5; g > 38; g -= 5) canvas.DrawCircle(x, y, g);

            canvas.StrokeLineCap = LineCap.Round;
            canvas.StrokeSize = 2;
            canvas.StrokeColor = Color.FromArgb("#5A5147");
            foreach (var g in new[] { radius - 10, radius - 20, radius - 30 })
            {
                var arc = new RectF(x - g, y - g, g * 2, g * 2);
                canvas.DrawArc(arc, 65, 25, true, false);
                canvas.DrawArc(arc, 245, 205, true, false);
            }

            canvas.FillColor = Amber;
            canvas.FillCircle(x, y, 32);
            canvas.StrokeColor = Back;
            canvas.StrokeSize = 3;
            canvas.DrawLine(x - 9, y - 19, x + 9, y - 19);
            canvas.FillColor = Back;
            canvas.FillCircle(x, y, 5);
        }
    }
}
