using System;
using System.Collections.Generic;
using System.IO;
using MonggleNyang;

// 모든 자세/품종/옷을 한 장의 PPM 이미지로 그려 확인하는 도구.
var cells = new List<(Look, Frame, bool)>();
var basic = new Look();
Pose[] poses = { Pose.Stand, Pose.Walk, Pose.Walk, Pose.Sit, Pose.Loaf, Pose.Jump, Pose.Dangle, Pose.Fall, Pose.Eat };
for (int i = 0; i < poses.Length; i++)
{
    var f = Frame.Of(poses[i]);
    if (poses[i] == Pose.Walk) f.Leg = i == 1 ? 1 : 3;
    if (poses[i] == Pose.Loaf) f.Eyes = Eyes.Closed;
    if (poses[i] == Pose.Jump) f.Eyes = Eyes.Happy;
    if (poses[i] == Pose.Fall) { f.Eyes = Eyes.Sparkle; f.Mouth = Mouth.Open; }
    if (poses[i] == Pose.Eat) { f.Bowl = true; f.Eyes = Eyes.Happy; f.Mouth = Mouth.Open; }
    cells.Add((basic, f, false));
}
foreach (var e in new[] { Eyes.Open, Eyes.Closed, Eyes.Happy, Eyes.Sparkle, Eyes.Squeeze, Eyes.Sad })
{
    var f = Frame.Of(Pose.Stand, e, e == Eyes.Sparkle ? Ears.Perk : e == Eyes.Sad ? Ears.Down : Ears.Normal, e == Eyes.Squeeze ? Mouth.Open : Mouth.Cat);
    f.Tear = e == Eyes.Sad;
    cells.Add((basic, f, true));
}
foreach (var b in Catalog.Breeds) cells.Add((new Look { Breed = b.Id }, Frame.Of(Pose.Sit), false));
foreach (var o in Catalog.Outfits)
{
    var l = new Look();
    if (o.Slot == "head") l.Head = o.Id; else if (o.Slot == "face") l.Face = o.Id; else l.Neck = o.Id;
    cells.Add((l, Frame.Of(Pose.Stand), false));
}
int cols = 9, S = 4, pad = 4, cw = 32 * S + pad;
int rows = (cells.Count + cols - 1) / cols;
int Wd = cols * cw, Ht = rows * cw;
var img = new uint[Wd * Ht];
for (int i = 0; i < img.Length; i++) img[i] = 0xFFC8E6C9;
var px = new uint[32 * 32];
for (int c = 0; c < cells.Count; c++)
{
    var (look, fr, left) = cells[c];
    Renderer.Render(px, look, fr, left);
    int ox = (c % cols) * cw, oy = (c / cols) * cw;
    for (int y = 0; y < 32 * S; y++)
        for (int x = 0; x < 32 * S; x++)
        {
            uint v = px[(y / S) * 32 + x / S];
            if ((v >> 24) != 0) img[(oy + y) * Wd + ox + x] = v;
        }
}
using var fs = File.Create(args.Length > 0 ? args[0] : "preview.ppm");
var hdr = System.Text.Encoding.ASCII.GetBytes($"P6\n{Wd} {Ht}\n255\n");
fs.Write(hdr);
foreach (var v in img) { fs.WriteByte((byte)(v >> 16)); fs.WriteByte((byte)(v >> 8)); fs.WriteByte((byte)v); }
