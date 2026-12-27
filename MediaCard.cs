using System.Text.Json;
using Windows.Media;
using Windows.Storage.Streams;

namespace Vitrola;

/// <summary>
/// Cartão de mídia do Windows (perto do volume e na tela de bloqueio) e teclas de mídia do teclado.
/// Substitui o do WebView2, que apareceria como "Microsoft Edge WebView2".
/// </summary>
internal sealed class MediaCard
{
    private readonly SystemMediaTransportControls _controls;
    private (string Title, string Artist, string Art) _shown;

    /// <param name="command">Comando do player e argumento; é chamado fora da thread da interface.</param>
    public MediaCard(nint window, Action<string, string?> command)
    {
        _controls = SystemMediaTransportControlsInterop.GetForWindow(window);
        _controls.IsPlayEnabled = _controls.IsPauseEnabled = _controls.IsNextEnabled = _controls.IsPreviousEnabled = true;
        _controls.IsEnabled = false; // só aparece quando houver música
        _controls.ButtonPressed += (_, e) =>
        {
            var name = e.Button switch
            {
                SystemMediaTransportControlsButton.Play => "play",
                SystemMediaTransportControlsButton.Pause => "pause",
                SystemMediaTransportControlsButton.Next => "next",
                SystemMediaTransportControlsButton.Previous => "previous",
                _ => null,
            };
            if (name is not null) command(name, null);
        };
        _controls.PlaybackPositionChangeRequested += (_, e) =>
            command("seek", e.RequestedPlaybackPosition.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <param name="state">O mesmo estado enviado ao celular (state() em inject.js).</param>
    public void Update(JsonElement state)
    {
        string Text(string name) => state.GetProperty(name).GetString() ?? "";
        var now = (Title: Text("title"), Artist: Text("artist"), Art: Text("art"));
        _controls.IsEnabled = now.Title != "";
        if (now.Title == "") return;

        if (now != _shown)
        {
            _shown = now;
            var display = _controls.DisplayUpdater;
            display.ClearAll();
            display.Type = MediaPlaybackType.Music;
            display.MusicProperties.Title = now.Title;
            display.MusicProperties.Artist = now.Artist;
            if (Uri.TryCreate(now.Art, UriKind.Absolute, out var art) && art.Scheme == Uri.UriSchemeHttps)
                display.Thumbnail = RandomAccessStreamReference.CreateFromUri(art);
            display.Update();
        }
        _controls.PlaybackStatus = state.GetProperty("paused").GetBoolean() ? MediaPlaybackStatus.Paused : MediaPlaybackStatus.Playing;
        var end = TimeSpan.FromSeconds(state.GetProperty("duration").GetDouble());
        _controls.UpdateTimelineProperties(new SystemMediaTransportControlsTimelineProperties
        {
            EndTime = end, MaxSeekTime = end, Position = TimeSpan.FromSeconds(state.GetProperty("time").GetDouble()),
        });
    }
}
