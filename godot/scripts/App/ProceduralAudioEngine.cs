using Godot;

namespace Dracokith.App;

/// <summary>
/// Autoload singleton (<c>/root/Audio</c>) synthesizing 100% procedural 16-bit PCM <see cref="AudioStreamWav"/>
/// JRPG SFX at startup (zero external audio file dependencies) and driving the real-time 100 BPM
/// Rhythm Fishing Beat Clock honoring classic <em>Breath of Fire IV</em> percussive fishing cues.
/// Safe under headless Dummy audio driver.
/// </summary>
public partial class ProceduralAudioEngine : Node
{
    public const int SampleRate = 22050;
    public const double FishingBpm = 100.0;
    public const double BeatPeriodSeconds = 60.0 / FishingBpm; // 0.60s matching FishingEngine.BeatPeriodSeconds

    private const int SfxPoolSize = 8;

    /// <summary>
    /// Active autoload singleton instance (assigned in <see cref="_EnterTree"/>).
    /// </summary>
    public static ProceduralAudioEngine Instance { get; private set; } = null!;

    // Ascending D-major pentatonic scale (Hz): D5, E5, F#5, A5, B5, D6, E6, F#6
    private static readonly double[] PentatonicComboHz =
    [
        587.33, 659.25, 739.99, 880.00, 987.77, 1174.66, 1318.51, 1479.98
    ];

    private readonly AudioStreamPlayer[] _sfxPool = new AudioStreamPlayer[SfxPoolSize];
    private AudioStreamPlayer _beatPlayer = null!;
    private int _nextPoolIndex;

    private AudioStreamWav _sfxUiMove = null!;
    private AudioStreamWav _sfxUiConfirm = null!;
    private AudioStreamWav _sfxUiCancel = null!;
    private AudioStreamWav _sfxFieldStrike = null!;
    private AudioStreamWav _sfxHitNormal = null!;
    private AudioStreamWav _sfxHitCrit = null!;
    private AudioStreamWav[] _sfxComboSteps = [];
    private AudioStreamWav _sfxDragonTransform = null!;
    private AudioStreamWav _sfxKithSiphon = null!;
    private AudioStreamWav _sfxReserveVent = null!;
    private AudioStreamWav _sfxOverburn = null!;
    private AudioStreamWav _sfxFishingCast = null!;
    private AudioStreamWav _sfxFishingSplash = null!;
    private AudioStreamWav _sfxFishingBite = null!;
    private AudioStreamWav _sfxVictoryFanfare = null!;
    private AudioStreamWav _sfxBongoAccent = null!;
    private AudioStreamWav _sfxBongoSoft = null!;
    private AudioStreamWav _sfxBongoGrace = null!;

    private bool _streamsBuilt;
    private bool _isDummyAudioDriver;
    private double _fishingBeatElapsed;
    private int _lastProcessedHalfBeat = -1;

    [Signal]
    public delegate void FishingBeatPulseEventHandler(int beatIndex, bool isAccent);

    public bool Muted { get; set; }

    public float MasterVolumeDb { get; set; } = -4.0f;

    public bool IsFishingBeatRunning { get; private set; }

    /// <summary>
    /// Normalized progress within the current 100 BPM beat (<c>[0.0, 1.0)</c>), where <c>0.0</c> is on-beat.
    /// </summary>
    public float CurrentBeatProgress01 { get; private set; }

    /// <summary>
    /// Monotonic 100 BPM beat counter while the Rhythm Fishing clock is running.
    /// </summary>
    public int CurrentBeatIndex { get; private set; }

    /// <summary>
    /// Elapsed seconds since <see cref="StartFishingBeat"/> was invoked.
    /// </summary>
    public double FishingBeatElapsedSeconds => _fishingBeatElapsed;

    public override void _EnterTree()
    {
        Instance = this;
    }

    public override void _Ready()
    {
        EnsureInitialized();
    }

    public override void _ExitTree()
    {
        StopFishingBeat();

        for (int i = 0; i < _sfxPool.Length; i++)
        {
            AudioStreamPlayer? player = _sfxPool[i];
            if (player is not null && GodotObject.IsInstanceValid(player))
            {
                player.Stop();
                player.Stream = null;
            }
        }

        if (_beatPlayer is not null && GodotObject.IsInstanceValid(_beatPlayer))
        {
            _beatPlayer.Stop();
            _beatPlayer.Stream = null;
        }

        if (ReferenceEquals(Instance, this))
        {
            Instance = null!;
        }
    }

    public override void _Process(double delta)
    {
        if (!IsFishingBeatRunning)
        {
            return;
        }

        _fishingBeatElapsed += Math.Max(0.0, delta);

        int beatIdx = (int)Math.Floor(_fishingBeatElapsed / BeatPeriodSeconds);
        double phaseInBeat = _fishingBeatElapsed - (beatIdx * BeatPeriodSeconds);
        CurrentBeatIndex = beatIdx;
        CurrentBeatProgress01 = (float)Math.Clamp(phaseInBeat / BeatPeriodSeconds, 0.0, 0.9999);

        // Process half-beat subdivisions for "To-to-ton To-ton To" (BoF IV wooden-bongo syncopation).
        double halfBeatPeriod = BeatPeriodSeconds * 0.5;
        int halfBeatIdx = (int)Math.Floor(_fishingBeatElapsed / halfBeatPeriod);
        if (halfBeatIdx > _lastProcessedHalfBeat)
        {
            for (int step = _lastProcessedHalfBeat + 1; step <= halfBeatIdx; step++)
            {
                int subInMeasure = step % 8; // 4 beats * 2 eighth-notes per measure
                bool isWholeBeat = (step & 1) == 0;
                if (isWholeBeat)
                {
                    int wholeBeat = step / 2;
                    bool isAccent = (wholeBeat % 4) == 0 || (wholeBeat % 4) == 2;
                    PlayBeatCue(isAccent ? _sfxBongoAccent : _sfxBongoSoft, isAccent ? -2.0f : -5.0f);
                    EmitSignal(SignalName.FishingBeatPulse, wholeBeat, isAccent);
                }
                else if (subInMeasure == 1 || subInMeasure == 5)
                {
                    // Soft syncopated wooden-bongo grace tap ("To-to-ton ... To-ton ... To")
                    PlayBeatCue(_sfxBongoGrace, -8.5f);
                }
            }

            _lastProcessedHalfBeat = halfBeatIdx;
        }
    }

    private void EnsureInitialized()
    {
        if (_streamsBuilt)
        {
            return;
        }

        for (int i = 0; i < SfxPoolSize; i++)
        {
            var player = new AudioStreamPlayer
            {
                Name = $"SfxPlayer_{i}"
            };
            AddChild(player);
            _sfxPool[i] = player;
        }

        _beatPlayer = new AudioStreamPlayer
        {
            Name = "FishingBeatPlayer"
        };
        AddChild(_beatPlayer);

        _isDummyAudioDriver = string.Equals(AudioServer.GetDriverName(), "Dummy", StringComparison.OrdinalIgnoreCase);
        SynthesizeAllClips();
        _streamsBuilt = true;
    }

    // =========================================================================
    // Public SFX Playback API
    // =========================================================================

    public void PlayUiMove() => PlayClip(_sfxUiMove, -4.0f);

    public void PlayUiConfirm() => PlayClip(_sfxUiConfirm, -2.5f);

    public void PlayUiCancel() => PlayClip(_sfxUiCancel, -3.5f);

    public void PlayFieldStrike() => PlayClip(_sfxFieldStrike, -1.5f);

    public void PlayHit(bool crit = false) =>
        PlayClip(crit ? _sfxHitCrit : _sfxHitNormal, crit ? 0.0f : -1.5f);

    public void PlayComboChime(int comboStep)
    {
        EnsureInitialized();
        if (_sfxComboSteps.Length == 0)
        {
            return;
        }

        int idx = Math.Clamp(comboStep <= 0 ? 0 : comboStep - 1, 0, _sfxComboSteps.Length - 1);
        PlayClip(_sfxComboSteps[idx], -1.5f);
    }

    public void PlayDragonTransform() => PlayClip(_sfxDragonTransform, 0.5f);

    public void PlayKithSiphon() => PlayClip(_sfxKithSiphon, -1.0f);

    public void PlayReserveVent() => PlayClip(_sfxReserveVent, -1.5f);

    public void PlayOverburn() => PlayClip(_sfxOverburn, 0.5f);

    public void PlayFishingCast() => PlayClip(_sfxFishingCast, -2.0f);

    public void PlayFishingSplash() => PlayClip(_sfxFishingSplash, -2.0f);

    public void PlayFishingBite() => PlayClip(_sfxFishingBite, -0.5f);

    public void PlayVictoryFanfare() => PlayClip(_sfxVictoryFanfare, -1.0f);

    // =========================================================================
    // Real-Time 100 BPM Rhythm Fishing Beat Clock
    // =========================================================================

    public void StartFishingBeat()
    {
        EnsureInitialized();
        _fishingBeatElapsed = 0.0;
        CurrentBeatIndex = 0;
        CurrentBeatProgress01 = 0.0f;
        _lastProcessedHalfBeat = 0;
        IsFishingBeatRunning = true;

        PlayBeatCue(_sfxBongoAccent, -2.0f);
        EmitSignal(SignalName.FishingBeatPulse, 0, true);
    }

    public void StopFishingBeat()
    {
        IsFishingBeatRunning = false;
        CurrentBeatProgress01 = 0.0f;
        CurrentBeatIndex = 0;
        _fishingBeatElapsed = 0.0;
        _lastProcessedHalfBeat = -1;
        if (_beatPlayer is not null && GodotObject.IsInstanceValid(_beatPlayer))
        {
            _beatPlayer.Stop();
        }
    }

    /// <summary>
    /// Returns the signed offset in seconds from the nearest 100 BPM beat (<c>[-0.30, +0.30]</c>).
    /// Negative values indicate slightly early; positive values indicate slightly late; <c>0.0</c> is exact.
    /// Passes directly into <c>FishingEngine.TwitchOnBeat(session, Audio.GetBeatTimingOffsetSeconds())</c>.
    /// </summary>
    public double GetBeatTimingOffsetSeconds()
    {
        if (!IsFishingBeatRunning)
        {
            return 0.0;
        }

        double phase = _fishingBeatElapsed % BeatPeriodSeconds;
        return phase <= (BeatPeriodSeconds * 0.5)
            ? phase
            : phase - BeatPeriodSeconds;
    }

    private void PlayClip(AudioStreamWav? clip, float volumeOffsetDb = 0.0f)
    {
        if (Muted || clip is null)
        {
            return;
        }

        EnsureInitialized();
        if (_isDummyAudioDriver)
        {
            return;
        }

        AudioStreamPlayer player = _sfxPool[_nextPoolIndex];
        _nextPoolIndex = (_nextPoolIndex + 1) % SfxPoolSize;
        if (!GodotObject.IsInstanceValid(player))
        {
            return;
        }

        player.Stream = clip;
        player.VolumeDb = MasterVolumeDb + volumeOffsetDb;
        player.Play();
    }

    private void PlayBeatCue(AudioStreamWav? clip, float volumeOffsetDb)
    {
        if (Muted || clip is null || _isDummyAudioDriver || _beatPlayer is null || !GodotObject.IsInstanceValid(_beatPlayer))
        {
            return;
        }

        _beatPlayer.Stream = clip;
        _beatPlayer.VolumeDb = MasterVolumeDb + volumeOffsetDb;
        _beatPlayer.Play();
    }

    // =========================================================================
    // Procedural PCM Waveform Synthesis (16-bit Mono @ 22050 Hz)
    // =========================================================================

    private void SynthesizeAllClips()
    {
        _sfxUiMove = BuildPcmClip(0.055, (t, dur) =>
        {
            double env = ExpDecay(t, 0.016) * FadeOut(t, dur, 0.01);
            double freq = 520.0 + (180.0 * (t / dur));
            return (0.65 * Triangle(freq * t) + 0.35 * Sine(freq * 2.0 * t)) * env * 0.45;
        });

        _sfxUiConfirm = BuildPcmClip(0.16, (t, dur) =>
        {
            double note1 = t < 0.07 ? Sine(587.33 * t) * ExpDecay(t, 0.045) : 0.0;
            double t2 = Math.Max(0.0, t - 0.055);
            double note2 = t >= 0.055
                ? (0.7 * Sine(880.0 * t2) + 0.3 * Sine(1760.0 * t2)) * ExpDecay(t2, 0.065)
                : 0.0;
            return (note1 * 0.5 + note2 * 0.6) * FadeOut(t, dur, 0.02);
        });

        _sfxUiCancel = BuildPcmClip(0.11, (t, dur) =>
        {
            double freq = 420.0 - (140.0 * (t / dur));
            double env = ExpDecay(t, 0.038) * FadeOut(t, dur, 0.015);
            return (0.75 * Triangle(freq * t) + 0.25 * Sine(freq * 0.5 * t)) * env * 0.45;
        });

        _sfxFieldStrike = BuildPcmClip(0.18, (t, dur) =>
        {
            double sweepFreq = 780.0 * Math.Pow(0.22, t / dur);
            double whoosh = PseudoNoise(t, 17) * ExpDecay(t, 0.055) * 0.42;
            double blade = (0.65 * Sine(sweepFreq * t) + 0.35 * Sine(sweepFreq * 2.4 * t)) * ExpDecay(t, 0.045) * 0.55;
            return (whoosh + blade) * FadeOut(t, dur, 0.02);
        });

        _sfxHitNormal = BuildPcmClip(0.16, (t, dur) =>
        {
            double bodyFreq = 165.0 * Math.Pow(0.32, t / dur);
            double thud = Sine(bodyFreq * t) * ExpDecay(t, 0.045) * 0.72;
            double crunch = PseudoNoise(t, 31) * ExpDecay(t, 0.022) * 0.55;
            return Math.Tanh((thud + crunch) * 1.4) * 0.75 * FadeOut(t, dur, 0.02);
        });

        _sfxHitCrit = BuildPcmClip(0.28, (t, dur) =>
        {
            double subFreq = 190.0 * Math.Pow(0.24, t / dur);
            double impact = (Sine(subFreq * t) * 0.75 + PseudoNoise(t, 53) * ExpDecay(t, 0.03) * 0.55) * ExpDecay(t, 0.075);
            double sparkle = (0.55 * Sine(1174.66 * t) + 0.45 * Sine(1760.0 * t)) * ExpDecay(t, 0.11) * 0.45;
            return Math.Tanh((impact + sparkle) * 1.35) * 0.8 * FadeOut(t, dur, 0.03);
        });

        _sfxComboSteps = new AudioStreamWav[PentatonicComboHz.Length];
        for (int i = 0; i < PentatonicComboHz.Length; i++)
        {
            double baseHz = PentatonicComboHz[i];
            double fifthHz = baseHz * 1.4983;
            _sfxComboSteps[i] = BuildPcmClip(0.26, (t, dur) =>
            {
                double attack = Math.Min(1.0, t / 0.008);
                double env = attack * ExpDecay(t, 0.095) * FadeOut(t, dur, 0.03);
                double bell = 0.62 * Sine(baseHz * t) + 0.26 * Sine(baseHz * 2.0 * t) + 0.12 * Sine(fifthHz * t);
                return bell * env * 0.62;
            });
        }

        _sfxDragonTransform = BuildPcmClip(0.72, (t, dur) =>
        {
            double progress = t / dur;
            double subHz = 72.0 + 48.0 * progress;
            double roar = Math.Tanh((Sine(subHz * t) + 0.5 * Saw(subHz * 1.5 * t) + 0.35 * PseudoNoise(t, 71)) * 1.6)
                          * Math.Min(1.0, t / 0.05) * ExpDecay(t, 0.28) * 0.52;
            double chordAttack = Math.Clamp((t - 0.10) / 0.12, 0.0, 1.0);
            double shimmer = (0.45 * Sine(293.66 * t) + 0.35 * Sine(440.0 * t) + 0.25 * Sine(587.33 * t) + 0.18 * Sine(880.0 * t))
                             * chordAttack * ExpDecay(Math.Max(0.0, t - 0.10), 0.32) * 0.48;
            return Math.Clamp((roar + shimmer) * FadeOut(t, dur, 0.08), -0.95, 0.95);
        });

        _sfxKithSiphon = BuildPcmClip(0.36, (t, dur) =>
        {
            double progress = t / dur;
            double sweepHz = 330.0 + 550.0 * progress * progress;
            double env = Math.Min(1.0, t / 0.02) * ExpDecay(t, 0.16) * FadeOut(t, dur, 0.05);
            double wave = 0.55 * Sine(sweepHz * t) + 0.30 * Sine(sweepHz * 1.5 * t) + 0.15 * Triangle(660.0 * t);
            return wave * env * 0.60;
        });

        _sfxReserveVent = BuildPcmClip(0.42, (t, dur) =>
        {
            double progress = t / dur;
            double steam = PseudoNoise(t, 97) * Math.Min(1.0, t / 0.03) * ExpDecay(t, 0.16) * 0.32;
            double chimeHz = 659.25 - 120.0 * progress;
            double calm = (0.65 * Sine(chimeHz * t) + 0.35 * Sine(chimeHz * 1.5 * t)) * ExpDecay(t, 0.18) * 0.48;
            return (steam + calm) * FadeOut(t, dur, 0.06);
        });

        _sfxOverburn = BuildPcmClip(0.68, (t, dur) =>
        {
            double pulse = (Math.Sin(2.0 * Math.PI * 14.0 * t) > 0.0) ? 1.0 : 0.35;
            double alarm = Saw((520.0 - 220.0 * (t / dur)) * t) * pulse * ExpDecay(t, 0.22) * 0.36;
            double boom = Math.Tanh((Sine((110.0 - 65.0 * (t / dur)) * t) + 0.6 * PseudoNoise(t, 113)) * 1.8)
                          * ExpDecay(t, 0.26) * 0.62;
            return Math.Clamp((alarm + boom) * FadeOut(t, dur, 0.08), -0.95, 0.95);
        });

        _sfxFishingCast = BuildPcmClip(0.30, (t, dur) =>
        {
            double p = t / dur;
            double arcHz = 360.0 + 620.0 * Math.Sin(Math.PI * p);
            double env = Math.Sin(Math.PI * p) * FadeOut(t, dur, 0.04);
            return (0.6 * Sine(arcHz * t) + 0.25 * PseudoNoise(t, 131)) * env * 0.45;
        });

        _sfxFishingSplash = BuildPcmClip(0.26, (t, dur) =>
        {
            double p = t / dur;
            double plopHz = 260.0 + 480.0 * p;
            double plop = Sine(plopHz * t) * ExpDecay(t, 0.055) * 0.55;
            double spray = PseudoNoise(t, 151) * Math.Min(1.0, t / 0.02) * ExpDecay(t, 0.085) * 0.42;
            return (plop + spray) * FadeOut(t, dur, 0.04);
        });

        _sfxFishingBite = BuildPcmClip(0.32, (t, dur) =>
        {
            double ring1 = Sine(987.77 * t) * ExpDecay(t, 0.07);
            double t2 = Math.Max(0.0, t - 0.09);
            double ring2 = t >= 0.09 ? (0.7 * Sine(1318.51 * t2) + 0.3 * Sine(1975.53 * t2)) * ExpDecay(t2, 0.11) : 0.0;
            double splash = PseudoNoise(t, 173) * ExpDecay(t, 0.04) * 0.25;
            return (ring1 * 0.55 + ring2 * 0.65 + splash) * FadeOut(t, dur, 0.04);
        });

        // Celebratory classic JRPG fanfare: D4 -> F#4 -> A4 -> B4 -> D5 sustained chord
        _sfxVictoryFanfare = BuildPcmClip(1.15, (t, dur) =>
        {
            double[] starts = [0.00, 0.11, 0.22, 0.33, 0.46];
            double[] freqs = [293.66, 369.99, 440.00, 493.88, 587.33];
            double sum = 0.0;
            for (int i = 0; i < starts.Length; i++)
            {
                if (t >= starts[i])
                {
                    double nt = t - starts[i];
                    double decay = i == starts.Length - 1 ? 0.42 : 0.14;
                    double env = Math.Min(1.0, nt / 0.012) * ExpDecay(nt, decay);
                    double f = freqs[i];
                    sum += (0.58 * Sine(f * nt) + 0.26 * Triangle(f * 2.0 * nt) + 0.16 * Sine(f * 1.5 * nt)) * env;
                }
            }

            if (t >= 0.46)
            {
                double ct = t - 0.46;
                double cEnv = Math.Min(1.0, ct / 0.02) * ExpDecay(ct, 0.48);
                sum += (0.35 * Sine(369.99 * ct) + 0.35 * Sine(440.00 * ct)) * cEnv;
            }

            return Math.Clamp(sum * 0.36 * FadeOut(t, dur, 0.12), -0.95, 0.95);
        });

        // Warm wooden-bongo percussive cues for 100 BPM Rhythm Fishing ("Tototon Toton To")
        _sfxBongoAccent = BuildPcmClip(0.11, (t, dur) =>
        {
            double pitch = 235.0 * Math.Pow(0.62, t / dur);
            double skin = (0.78 * Sine(pitch * t) + 0.22 * Triangle(pitch * 1.6 * t)) * ExpDecay(t, 0.032);
            double slap = PseudoNoise(t, 191) * ExpDecay(t, 0.007) * 0.30;
            return (skin + slap) * 0.62 * FadeOut(t, dur, 0.015);
        });

        _sfxBongoSoft = BuildPcmClip(0.095, (t, dur) =>
        {
            double pitch = 310.0 * Math.Pow(0.68, t / dur);
            double skin = (0.80 * Sine(pitch * t) + 0.20 * Triangle(pitch * 1.5 * t)) * ExpDecay(t, 0.026);
            return skin * 0.52 * FadeOut(t, dur, 0.015);
        });

        _sfxBongoGrace = BuildPcmClip(0.07, (t, dur) =>
        {
            double pitch = 385.0 * Math.Pow(0.75, t / dur);
            return Sine(pitch * t) * ExpDecay(t, 0.018) * 0.42 * FadeOut(t, dur, 0.01);
        });
    }

    private static AudioStreamWav BuildPcmClip(double durationSeconds, Func<double, double, double> sampleGenerator)
    {
        int sampleCount = Math.Max(1, (int)Math.Round(durationSeconds * SampleRate));
        byte[] pcmBytes = new byte[sampleCount * 2];

        for (int i = 0; i < sampleCount; i++)
        {
            double t = (double)i / SampleRate;
            double value = Math.Clamp(sampleGenerator(t, durationSeconds), -1.0, 1.0);
            short pcm = (short)Math.Round(value * 32767.0);
            int offset = i * 2;
            pcmBytes[offset] = (byte)(pcm & 0xFF);
            pcmBytes[offset + 1] = (byte)((pcm >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            Stereo = false,
            MixRate = SampleRate,
            Data = pcmBytes
        };
    }

    private static double Sine(double cycles) => Math.Sin(2.0 * Math.PI * cycles);

    private static double Triangle(double cycles)
    {
        double frac = cycles - Math.Floor(cycles);
        return 4.0 * Math.Abs(frac - 0.5) - 1.0;
    }

    private static double Saw(double cycles)
    {
        double frac = cycles - Math.Floor(cycles);
        return (2.0 * frac) - 1.0;
    }

    private static double ExpDecay(double t, double tau) => Math.Exp(-t / Math.Max(0.0001, tau));

    private static double FadeOut(double t, double duration, double fadeSeconds)
    {
        double remaining = duration - t;
        return remaining >= fadeSeconds ? 1.0 : Math.Clamp(remaining / Math.Max(0.0001, fadeSeconds), 0.0, 1.0);
    }

    private static double PseudoNoise(double t, uint seed)
    {
        uint n = (uint)(t * SampleRate) + (seed * 747796405u);
        n ^= n >> 13;
        n *= 1274126177u;
        n ^= n >> 16;
        return ((n & 0xFFFF) / 32767.5) - 1.0;
    }
}
