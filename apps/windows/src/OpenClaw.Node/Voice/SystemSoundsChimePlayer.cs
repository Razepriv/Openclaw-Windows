using System.Media;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Voice;

namespace OpenClaw.Node.Voice;

/// <summary>
/// Minimal chime player. Phase 2 uses <see cref="SystemSounds"/> for a
/// reliable cross-device starting point (no chime asset dependencies, no
/// out-of-box permission prompts). Phase 3 can upgrade to bundled .wav files
/// or to NAudio-driven playback for higher-fidelity custom chimes.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SystemSoundsChimePlayer : IChimePlayer
{
    private readonly ILogger<SystemSoundsChimePlayer> _logger;

    public SystemSoundsChimePlayer(ILogger<SystemSoundsChimePlayer>? logger = null)
    {
        _logger = logger ?? NullLogger<SystemSoundsChimePlayer>.Instance;
    }

    public void Play(VoiceWakeChime chime)
    {
        if (chime == VoiceWakeChime.None) return;
        try
        {
            var sound = chime switch
            {
                VoiceWakeChime.Classic => SystemSounds.Exclamation,
                VoiceWakeChime.Custom => SystemSounds.Asterisk,
                _ => SystemSounds.Beep, // Subtle default
            };
            sound.Play();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to play chime {Chime}", chime);
        }
    }
}

/// <summary>Plays a chime identified by <see cref="VoiceWakeChime"/>.</summary>
public interface IChimePlayer
{
    void Play(VoiceWakeChime chime);
}
