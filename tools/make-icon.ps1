# Renders LedBeat\Resources\app.ico from the geometry of Lucide's "audio-lines" icon
# (ISC License, Copyright (c) 2026 Lucide Icons and Contributors, https://lucide.dev/icons/audio-lines).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\make-icon.ps1
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$root = Split-Path -Parent $PSScriptRoot
$src = @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

public static class IconMaker {
    static GraphicsPath RoundRect(RectangleF r, float radius) {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2f, Math.Min(r.Width, r.Height));
        if (d <= 0.01f) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    static void FillRound(Graphics g, RectangleF r, float radius, Brush b) {
        using (var p = RoundRect(r, radius)) g.FillPath(b, p);
    }

    public static Bitmap Render(int size) {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        bmp.SetResolution(96f, 96f);
        using (var g = Graphics.FromImage(bmp)) {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(size / 256f, size / 256f);

            var tile = new RectangleF(7f, 7f, 242f, 242f);
            using (var bg = new LinearGradientBrush(new PointF(10, 8), new PointF(246, 248),
                       Color.FromArgb(31, 48, 80), Color.FromArgb(6, 10, 19))) {
                FillRound(g, tile, 56f, bg);
            }

            using (var clip = RoundRect(tile, 56f)) {
                g.SetClip(clip);
                using (var glow = new GraphicsPath()) {
                    glow.AddEllipse(38f, 20f, 196f, 196f);
                    using (var pg = new PathGradientBrush(glow)) {
                        pg.CenterPoint = new PointF(128f, 110f);
                        pg.CenterColor = Color.FromArgb(56, 245, 196, 92);
                        pg.SurroundColors = new[] { Color.FromArgb(0, 245, 196, 92) };
                        g.FillPath(pg, glow);
                    }
                }
                g.ResetClip();
            }

            float rimW = Math.Max(4.2f, 1.0f * 256f / size);
            using (var rim = new LinearGradientBrush(new PointF(8, 8), new PointF(248, 248),
                       Color.FromArgb(255, 255, 226, 156), Color.FromArgb(230, 214, 152, 52))) {
                using (var pen = new Pen(rim, rimW)) {
                    using (var rp = RoundRect(new RectangleF(9.2f, 9.2f, 237.6f, 237.6f), 54f))
                        g.DrawPath(pen, rp);
                }
            }

            // Lucide "audio-lines" geometry, viewBox 0 0 24 24, stroke 2, round caps.
            float scale = 7.2f;
            float ox = 128f - 12f * scale;
            float oy = 128f - 12f * scale;
            using (var path = new GraphicsPath()) {
                float[,] segs = { {2,10,2,13}, {6,6,6,17}, {10,3,10,21}, {14,8,14,15}, {18,5,18,18}, {22,10,22,13} };
                for (int i = 0; i < segs.GetLength(0); i++) {
                    path.StartFigure();
                    path.AddLine(ox + segs[i,0] * scale, oy + segs[i,1] * scale,
                                 ox + segs[i,2] * scale, oy + segs[i,3] * scale);
                }
                float stroke = Math.Max(2.0f * scale, 1.0f * 256f / size);
                if (size <= 20) stroke = Math.Max(stroke, 1.15f * 256f / size);
                float glowAdd = Math.Max(3f, 10f * size / 256f);
                using (var glow = new Pen(Color.FromArgb(55, 245, 196, 92), stroke + glowAdd)) {
                    glow.StartCap = LineCap.Round; glow.EndCap = LineCap.Round;
                    g.DrawPath(glow, path);
                }
                using (var grad = new LinearGradientBrush(new PointF(0, oy + 2 * scale), new PointF(0, oy + 22 * scale),
                           Color.FromArgb(255, 255, 234, 176), Color.FromArgb(255, 226, 161, 52))) {
                    using (var pen = new Pen(grad, stroke)) {
                        pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round;
                        g.DrawPath(pen, path);
                    }
                }
            }
        }
        return bmp;
    }

    static byte[] MakeDib(Bitmap bmp) {
        int w = bmp.Width, h = bmp.Height;
        var locked = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        byte[] pixels = new byte[locked.Stride * h];
        Marshal.Copy(locked.Scan0, pixels, 0, pixels.Length);
        bmp.UnlockBits(locked);
        int maskStride = ((w + 31) / 32) * 4;
        using (var ms = new MemoryStream()) {
            using (var bw = new BinaryWriter(ms)) {
                bw.Write((uint)40);
                bw.Write(w);
                bw.Write(h * 2);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)0);
                bw.Write((uint)(w * h * 4));
                bw.Write(0); bw.Write(0); bw.Write((uint)0); bw.Write((uint)0);
                for (int y = h - 1; y >= 0; y--)
                    bw.Write(pixels, y * locked.Stride, w * 4);
                bw.Write(new byte[h * maskStride]);
            }
            return ms.ToArray();
        }
    }

    public static void SaveIco(string path, int[] sizes) {
        var frames = new List<byte[]>();
        foreach (int sz in sizes) {
            using (var bmp = Render(sz)) {
                if (sz >= 256) {
                    using (var ms = new MemoryStream()) {
                        bmp.Save(ms, ImageFormat.Png);
                        frames.Add(ms.ToArray());
                    }
                } else {
                    frames.Add(MakeDib(bmp));
                }
            }
        }
        using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write)) {
            using (var bw = new BinaryWriter(fs)) {
                bw.Write((ushort)0); bw.Write((ushort)1); bw.Write((ushort)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++) {
                    int sz = sizes[i];
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)(sz >= 256 ? 0 : sz));
                    bw.Write((byte)0); bw.Write((byte)0);
                    bw.Write((ushort)1); bw.Write((ushort)32);
                    bw.Write((uint)frames[i].Length);
                    bw.Write((uint)offset);
                    offset += frames[i].Length;
                }
                for (int i = 0; i < frames.Count; i++) bw.Write(frames[i]);
            }
        }
    }
}
'@
Add-Type -TypeDefinition $src -ReferencedAssemblies System.Drawing
$out = Join-Path $root 'LedBeat\Resources\app.ico'
[IconMaker]::SaveIco($out, @(16,24,32,48,64,128,256))
Write-Output "ICO_OK $out"
