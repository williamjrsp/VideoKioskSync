using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace VideoKioskSync.Client
{
    public enum ChimeKind
    {
        Success,
        Alert,
        Connected,
        Disconnected
    }

    public static class ChimePlayer
    {
        private static readonly object _chimeLock = new object();
        private static byte[] _successChimeWav;
        private static byte[] _alertChimeWav;
        private static byte[] _connectedChimeWav;
        private static byte[] _disconnectedChimeWav;

        private static byte[] BuildChimeWav(double[][] notes)
        {
            const int sampleRate = 44100;
            var samples = new List<short>();
            for (int n = 0; n < notes.Length; n++)
            {
                double freq = notes[n][0];
                double durMs = notes[n][1];
                double amp = notes[n][2];
                int count = (int)(sampleRate * durMs / 1000.0);
                for (int i = 0; i < count; i++)
                {
                    double t = i / (double)sampleRate;
                    double env = Math.Min(1.0, i / (sampleRate * 0.008)) * Math.Exp(-4.5 * t / (durMs / 1000.0));
                    double val = amp * env * (Math.Sin(2.0 * Math.PI * freq * t) + 0.18 * Math.Sin(4.0 * Math.PI * freq * t));
                    int pcm = (int)(val * 32767.0);
                    if (pcm > 32767) pcm = 32767;
                    if (pcm < -32767) pcm = -32767;
                    samples.Add((short)pcm);
                }
            }

            int dataBytes = samples.Count * 2;
            using (var ms = new MemoryStream(44 + dataBytes))
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataBytes);
                bw.Write(Encoding.ASCII.GetBytes("WAVEfmt "));
                bw.Write(16);
                bw.Write((short)1);
                bw.Write((short)1);
                bw.Write(sampleRate);
                bw.Write(sampleRate * 2);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(Encoding.ASCII.GetBytes("data"));
                bw.Write(dataBytes);
                for (int i = 0; i < samples.Count; i++)
                {
                    bw.Write(samples[i]);
                }
                bw.Flush();
                return ms.ToArray();
            }
        }

        public static void Play(ChimeKind kind)
        {
            try
            {
                byte[] wav;
                if (kind == ChimeKind.Alert)
                {
                    if (_alertChimeWav == null)
                    {
                        _alertChimeWav = BuildChimeWav(new double[][] {
                            new double[] { 369.99, 100.0, 0.32 },
                            new double[] { 0.0, 45.0, 0.0 },
                            new double[] { 293.66, 175.0, 0.30 }
                        });
                    }
                    wav = _alertChimeWav;
                }
                else if (kind == ChimeKind.Disconnected)
                {
                    if (_disconnectedChimeWav == null)
                    {
                        _disconnectedChimeWav = BuildChimeWav(new double[][] {
                            new double[] { 440.00, 75.0, 0.28 },
                            new double[] { 329.63, 135.0, 0.26 }
                        });
                    }
                    wav = _disconnectedChimeWav;
                }
                else if (kind == ChimeKind.Connected)
                {
                    if (_connectedChimeWav == null)
                    {
                        _connectedChimeWav = BuildChimeWav(new double[][] {
                            new double[] { 523.25, 65.0, 0.28 },
                            new double[] { 783.99, 145.0, 0.30 }
                        });
                    }
                    wav = _connectedChimeWav;
                }
                else
                {
                    if (_successChimeWav == null)
                    {
                        _successChimeWav = BuildChimeWav(new double[][] {
                            new double[] { 880.0, 140.0, 0.35 },
                            new double[] { 1174.66, 260.0, 0.35 }
                        });
                    }
                    wav = _successChimeWav;
                }

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    if (!Monitor.TryEnter(_chimeLock)) return;
                    try
                    {
                        using (var ms = new MemoryStream(wav))
                        using (var sp = new System.Media.SoundPlayer(ms))
                        {
                            sp.PlaySync();
                        }
                    }
                    catch { }
                    finally
                    {
                        Monitor.Exit(_chimeLock);
                    }
                });
            }
            catch { }
        }
    }
}
