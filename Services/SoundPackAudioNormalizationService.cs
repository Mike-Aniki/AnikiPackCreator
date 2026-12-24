using System.Buffers.Binary;

namespace AnikiVisualPackCreator.Services;

public sealed class SoundPackAudioAnalysis
{
    public bool IsSupported { get; init; }
    public double ActiveRmsDb { get; init; } = double.NegativeInfinity;
    public double PeakDb { get; init; } = double.NegativeInfinity;
    public bool IsEffectivelySilent { get; init; }
}

// Mesure RMS actif pour les effets courts.
public static class SoundPackAudioNormalizationService
{
    private const double ActiveGateDb = -60.0;

    public static SoundPackAudioAnalysis AnalyzeWaveFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (!TryReadWaveInfo(bytes, out var wave))
        {
            return new SoundPackAudioAnalysis { IsSupported = false };
        }

        var stats = Measure(bytes, wave);
        var activeRmsDb = stats.ActiveRms > 0 ? 20.0 * Math.Log10(stats.ActiveRms) : double.NegativeInfinity;
        var peakDb = stats.Peak > 0 ? 20.0 * Math.Log10(stats.Peak) : double.NegativeInfinity;
        return new SoundPackAudioAnalysis
        {
            IsSupported = true,
            ActiveRmsDb = activeRmsDb,
            PeakDb = peakDb,
            IsEffectivelySilent = stats.SampleCount == 0 || stats.ActiveRms <= DbToLinear(-70) || stats.Peak <= DbToLinear(-60)
        };
    }

    private static WaveStats Measure(byte[] bytes, WaveInfo wave)
    {
        var activeThreshold = DbToLinear(ActiveGateDb);
        double activeSquares = 0;
        long activeCount = 0;
        double allSquares = 0;
        long allCount = 0;
        double peak = 0;

        ForEachSample(bytes, wave, (sample, _) =>
        {
            var absolute = Math.Abs(sample);
            peak = Math.Max(peak, absolute);
            allSquares += sample * sample;
            allCount++;

            if (absolute >= activeThreshold)
            {
                activeSquares += sample * sample;
                activeCount++;
            }
        });

        if (activeCount == 0)
        {
            activeSquares = allSquares;
            activeCount = allCount;
        }

        var activeRms = activeCount == 0 ? 0 : Math.Sqrt(activeSquares / activeCount);
        return new WaveStats(activeRms, peak, allCount);
    }

    private static void ForEachSample(byte[] bytes, WaveInfo wave, Action<double, int> callback)
    {
        var bytesPerSample = wave.BitsPerSample / 8;
        if (bytesPerSample <= 0)
        {
            return;
        }

        var end = Math.Min(bytes.Length, wave.DataOffset + wave.DataLength);
        for (var offset = wave.DataOffset; offset + bytesPerSample <= end; offset += bytesPerSample)
        {
            callback(ReadSample(bytes, offset, wave), offset);
        }
    }

    private static double ReadSample(byte[] bytes, int offset, WaveInfo wave)
    {
        if (wave.IsFloat)
        {
            return wave.BitsPerSample switch
            {
                32 => BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4))),
                64 => BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(offset, 8))),
                _ => 0
            };
        }

        return wave.BitsPerSample switch
        {
            8 => (bytes[offset] - 128) / 128.0,
            16 => BinaryPrimitives.ReadInt16LittleEndian(bytes.AsSpan(offset, 2)) / 32768.0,
            24 => ReadInt24(bytes, offset) / 8388608.0,
            32 => BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4)) / 2147483648.0,
            _ => 0
        };
    }

    private static int ReadInt24(byte[] bytes, int offset)
    {
        var value = bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16);
        if ((value & 0x00800000) != 0)
        {
            value |= unchecked((int)0xFF000000);
        }

        return value;
    }

    private static bool TryReadWaveInfo(byte[] bytes, out WaveInfo info)
    {
        info = default;
        if (bytes.Length < 12 ||
            bytes[0] != (byte)'R' || bytes[1] != (byte)'I' || bytes[2] != (byte)'F' || bytes[3] != (byte)'F' ||
            bytes[8] != (byte)'W' || bytes[9] != (byte)'A' || bytes[10] != (byte)'V' || bytes[11] != (byte)'E')
        {
            return false;
        }

        ushort formatTag = 0;
        ushort channels = 0;
        uint sampleRate = 0;
        ushort bitsPerSample = 0;
        var isFloat = false;
        var haveFormat = false;
        var dataOffset = 0;
        var dataLength = 0;

        var offset = 12;
        while (offset + 8 <= bytes.Length)
        {
            var chunkSize = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset + 4, 4));
            var payloadOffset = offset + 8;
            if (chunkSize > int.MaxValue || payloadOffset > bytes.Length)
            {
                return false;
            }

            var available = Math.Min((int)chunkSize, bytes.Length - payloadOffset);
            var id = bytes.AsSpan(offset, 4);

            if (id.SequenceEqual("fmt "u8) && available >= 16)
            {
                formatTag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(payloadOffset, 2));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(payloadOffset + 2, 2));
                sampleRate = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(payloadOffset + 4, 4));
                bitsPerSample = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(payloadOffset + 14, 2));

                if (formatTag == 1)
                {
                    isFloat = false;
                    haveFormat = bitsPerSample is 8 or 16 or 24 or 32;
                }
                else if (formatTag == 3)
                {
                    isFloat = true;
                    haveFormat = bitsPerSample is 32 or 64;
                }
                else if (formatTag == 0xFFFE && available >= 40)
                {
                    // WAVE_FORMAT_EXTENSIBLE: first WORD of SubFormat GUID is the real format tag.
                    var subFormatTag = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(payloadOffset + 24, 2));
                    isFloat = subFormatTag == 3;
                    haveFormat = subFormatTag switch
                    {
                        1 => bitsPerSample is 8 or 16 or 24 or 32,
                        3 => bitsPerSample is 32 or 64,
                        _ => false
                    };
                }
            }
            else if (id.SequenceEqual("data"u8))
            {
                dataOffset = payloadOffset;
                dataLength = available;
            }

            if (haveFormat && dataOffset > 0)
            {
                break;
            }

            var paddedSize = (long)chunkSize + (chunkSize & 1);
            var next = payloadOffset + paddedSize;
            if (next > bytes.Length || next <= offset)
            {
                break;
            }

            offset = (int)next;
        }

        if (!haveFormat || dataOffset <= 0 || dataLength <= 0 || channels == 0 || sampleRate == 0)
        {
            return false;
        }

        info = new WaveInfo(dataOffset, dataLength, bitsPerSample, isFloat, channels, checked((int)sampleRate));
        return true;
    }

    private static double DbToLinear(double db) => Math.Pow(10.0, db / 20.0);

    private readonly record struct WaveInfo(int DataOffset, int DataLength, int BitsPerSample, bool IsFloat, int Channels, int SampleRate);
    private readonly record struct WaveStats(double ActiveRms, double Peak, long SampleCount);
}
