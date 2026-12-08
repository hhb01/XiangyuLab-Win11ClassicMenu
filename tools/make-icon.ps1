# 把 Codex 生成的圖示（白底）轉成透明背景 PNG 與多尺寸 .ico
param(
    [string]$Source = "$PSScriptRoot\..\assets\icon_source.png",
    [string]$OutDir = "$PSScriptRoot\..\assets"
)
Add-Type -AssemblyName System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

public static class IconMaker
{
    // 從四個角落洗掉白色背景，邊緣依白色混合比例算出透明度
    public static Bitmap RemoveWhiteCorners(Bitmap src)
    {
        int w = src.Width, h = src.Height;
        Bitmap bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp)) g.DrawImage(src, 0, 0, w, h);

        bool[] bg = new bool[w * h];
        Queue<int> q = new Queue<int>();
        int[] seeds = { 0, w - 1, (h - 1) * w, h * w - 1 };
        foreach (int s in seeds) { bg[s] = true; q.Enqueue(s); }
        while (q.Count > 0)
        {
            int p = q.Dequeue(); int x = p % w, y = p / w;
            int[] nx = { x - 1, x + 1, x, x };
            int[] ny = { y, y, y - 1, y + 1 };
            for (int i = 0; i < 4; i++)
            {
                if (nx[i] < 0 || ny[i] < 0 || nx[i] >= w || ny[i] >= h) continue;
                int n = ny[i] * w + nx[i];
                if (bg[n]) continue;
                Color c = bmp.GetPixel(nx[i], ny[i]);
                if (Math.Min(c.R, Math.Min(c.G, c.B)) > 225) { bg[n] = true; q.Enqueue(n); }
            }
        }
        // 背景 -> 透明；距離背景 4px 內的邊緣像素做去白混色
        int band = 4;
        int[] dist = new int[w * h];
        for (int i = 0; i < dist.Length; i++) dist[i] = bg[i] ? 0 : int.MaxValue;
        for (int pass = 0; pass < band; pass++)
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int p = y * w + x; if (dist[p] != int.MaxValue) continue;
                    if (dist[p - 1] == pass || dist[p + 1] == pass || dist[p - w] == pass || dist[p + w] == pass) dist[p] = pass + 1;
                }
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int p = y * w + x;
                if (bg[p]) { bmp.SetPixel(x, y, Color.Transparent); continue; }
                if (dist[p] > band) continue;
                Color c = bmp.GetPixel(x, y);
                // 漸層背景的紅色通道接近 0，所以紅色多寡 ≈ 白色混入量
                double a = 1.0 - c.R / 255.0;
                if (a <= 0.02) { bmp.SetPixel(x, y, Color.Transparent); continue; }
                if (a > 1) a = 1;
                Func<int, int> un = v => Math.Max(0, Math.Min(255, (int)Math.Round((v - (1 - a) * 255) / a)));
                bmp.SetPixel(x, y, Color.FromArgb((int)Math.Round(a * 255), un(c.R), un(c.G), un(c.B)));
            }
        return bmp;
    }

    public static Bitmap Resize(Bitmap src, int size)
    {
        Bitmap b = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.HighQuality;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            using (ImageAttributes ia = new ImageAttributes())
            {
                ia.SetWrapMode(WrapMode.TileFlipXY);
                g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
            }
        }
        return b;
    }

    public static void WriteIco(Bitmap master, int[] sizes, string path)
    {
        List<byte[]> pngs = new List<byte[]>();
        foreach (int s in sizes)
            using (Bitmap r = Resize(master, s))
            using (MemoryStream ms = new MemoryStream()) { r.Save(ms, ImageFormat.Png); pngs.Add(ms.ToArray()); }
        using (BinaryWriter bw = new BinaryWriter(File.Create(path)))
        {
            bw.Write((short)0); bw.Write((short)1); bw.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                bw.Write((byte)0); bw.Write((byte)0);
                bw.Write((short)1); bw.Write((short)32);
                bw.Write(pngs[i].Length); bw.Write(offset);
                offset += pngs[i].Length;
            }
            foreach (byte[] p in pngs) bw.Write(p);
        }
    }
}
'@

$src = [System.Drawing.Bitmap]::FromFile((Resolve-Path $Source))
$clean = [IconMaker]::RemoveWhiteCorners($src)
$src.Dispose()
$clean.Save("$OutDir\icon_1024.png", [System.Drawing.Imaging.ImageFormat]::Png)
$r = [IconMaker]::Resize($clean, 256); $r.Save("$OutDir\icon_256.png", [System.Drawing.Imaging.ImageFormat]::Png); $r.Dispose()
[IconMaker]::WriteIco($clean, @(256, 128, 64, 48, 32, 24, 16), "$OutDir\app.ico")
$clean.Dispose()
Get-ChildItem $OutDir | Select-Object Name, Length
