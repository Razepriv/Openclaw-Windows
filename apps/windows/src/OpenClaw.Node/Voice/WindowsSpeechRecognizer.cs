using System.Runtime.CompilerServices;
using System.Runtime.Versioning;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using OpenClaw.Core.Voice;
using Windows.Globalization;
using Windows.Media.SpeechRecognition;

namespace OpenClaw.Node.Voice;

/// <summary>
/// <see cref="ISpeechRecognizer"/> implementation backed by
/// <c>Windows.Media.SpeechRecognition</c>. Zero external NuGet dependencies —
/// pure WinRT interop available on Windows 10 1809+.
///
/// Falls back gracefully: if the system does not expose the Speech Recognition
/// service (corporate-locked SKUs, or the feature is uninstalled), the
/// constructor of the underlying <c>SpeechRecognizer</c> throws, the
/// <see cref="RecognizeAsync"/> method surfaces a descriptive exception, and
/// the coordinator downgrades to wake-only mode.
/// </summary>
[SupportedOSPlatform("windows10.0.17763.0")]
public sealed class WindowsSpeechRecognizer : ISpeechRecognizer
{
    private readonly ILogger<WindowsSpeechRecognizer> _logger;

    public WindowsSpeechRecognizer(ILogger<WindowsSpeechRecognizer>? logger = null)
    {
        _logger = logger ?? NullLogger<WindowsSpeechRecognizer>.Instance;
    }

    public async IAsyncEnumerable<SpeechRecognitionEvent> RecognizeAsync(
        string locale,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var recognizer = CreateRecognizer(locale);
        var channel = Channel.CreateUnbounded<SpeechRecognitionEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
        });

        void OnHypothesis(SpeechRecognizer _, SpeechRecognitionHypothesisGeneratedEventArgs args)
        {
            var text = args.Hypothesis?.Text ?? string.Empty;
            channel.Writer.TryWrite(new SpeechRecognitionEvent
            {
                Text = text,
                IsFinal = false,
            });
        }

        void OnResultGenerated(SpeechContinuousRecognitionSession _, SpeechContinuousRecognitionResultGeneratedEventArgs args)
        {
            var text = args.Result?.Text ?? string.Empty;
            double? confidence = args.Result?.Confidence switch
            {
                SpeechRecognitionConfidence.High => 0.9,
                SpeechRecognitionConfidence.Medium => 0.6,
                SpeechRecognitionConfidence.Low => 0.3,
                _ => null,
            };
            channel.Writer.TryWrite(new SpeechRecognitionEvent
            {
                Text = text,
                IsFinal = true,
                Confidence = confidence,
            });
            channel.Writer.TryComplete();
        }

        void OnCompleted(SpeechContinuousRecognitionSession _, SpeechContinuousRecognitionCompletedEventArgs __)
        {
            channel.Writer.TryComplete();
        }

        recognizer.HypothesisGenerated += OnHypothesis;
        recognizer.ContinuousRecognitionSession.ResultGenerated += OnResultGenerated;
        recognizer.ContinuousRecognitionSession.Completed += OnCompleted;

        await recognizer.CompileConstraintsAsync();
        await recognizer.ContinuousRecognitionSession.StartAsync();

        try
        {
            await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return evt;
                if (evt.IsFinal) break;
            }
        }
        finally
        {
            try { await recognizer.ContinuousRecognitionSession.StopAsync(); } catch { }
            recognizer.HypothesisGenerated -= OnHypothesis;
            recognizer.ContinuousRecognitionSession.ResultGenerated -= OnResultGenerated;
            recognizer.ContinuousRecognitionSession.Completed -= OnCompleted;
            recognizer.Dispose();
        }
    }

    private static SpeechRecognizer CreateRecognizer(string locale)
    {
        Language? lang = null;
        if (!string.IsNullOrWhiteSpace(locale))
        {
            try { lang = new Language(locale); } catch { lang = null; }
        }
        var recognizer = lang is null ? new SpeechRecognizer() : new SpeechRecognizer(lang);
        recognizer.Constraints.Add(new SpeechRecognitionTopicConstraint(
            SpeechRecognitionScenario.Dictation, "OpenClawDictation"));
        return recognizer;
    }

    public ValueTask DisposeAsync() => default;
}
