namespace NetieSpace.Views;

public partial class PreviewWindow
{
    /// <summary>
    /// MediaElement could not play a sound file (FLAC, Ogg, Opus and others on many PCs): play an AAC copy.
    /// Tried once per file, so a copy that also fails ends with a sentence and not a loop.
    /// </summary>
    private async Task PlayTranscodedAudioAsync()
    {
        const string cannot = "This PC cannot play this audio file.";
        var path = _currentFilePath;
        if (string.IsNullOrWhiteSpace(path) || !_ffmpeg.IsAvailable || PreviewVideo.Source != new Uri(path))
        {
            Say(cannot);
            return;
        }

        Say("Preparing this audio to play...");
        try
        {
            var prepared = await _ffmpeg.EnsurePlayableAudioAsync(path);
            // Another file may be showing by now.
            if (path != _currentFilePath)
                return;
            if (prepared is null)
            {
                Say(cannot);
                return;
            }
            PreviewVideo.Source = new Uri(prepared);
            PreviewVideo.Play();
            PlayPauseButton.Content = "Pause";
            Say("Playing a converted copy. The original is unchanged.");
        }
        catch (Exception ex)
        {
            Helpers.AppLogger.Warn($"audio transcode failed: {ex.Message}");
            if (path == _currentFilePath)
                Say(cannot);
        }
    }
}
