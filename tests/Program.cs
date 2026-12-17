using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Va11HallA.Formats;

// Builds a tiny GMS1-style (bytecode 16) data file in memory and reads it back.
var ms = new MemoryStream(); var w = new BinaryWriter(ms);
void U(long v) => w.Write((uint)v);
void Patch(long at, long v) { var p = ms.Position; ms.Position = at; U(v); ms.Position = p; }
long Slot() { var p = ms.Position; U(0); return p; }
long Begin(string n) { w.Write(Encoding.ASCII.GetBytes(n)); return Slot(); }
void End(long s) => Patch(s, ms.Position - s - 4);
long Str(string s) { U(s.Length); var p = ms.Position; w.Write(Encoding.UTF8.GetBytes(s)); w.Write((byte)0); return p; }

var form = Begin("FORM");
var c = Begin("GEN8"); w.Write(new byte[] { 0, 16, 0, 0 }); End(c);
c = Begin("STRG"); long sName = Str("annew_idle"), bName = Str("bg_bar"), mName = Str("mus_test"), type = Str(".ogg"), file = Str("mus_test.ogg"), xName = Str("sfx"); End(c);

c = Begin("TPAG"); long item = ms.Position;
foreach (var v in new ushort[] { 1, 0, 2, 2, 1, 1, 2, 2, 4, 4, 0 }) w.Write(v);
w.Write((ushort)0); End(c);

c = Begin("SPRT"); U(1); var sp = Slot(); Patch(sp, ms.Position);
U(sName); U(4); U(4); for (int i = 0; i < 11; i++) U(0); U(2); U(item); U(item); End(c);

c = Begin("BGND"); U(1); var bg = Slot(); Patch(bg, ms.Position); U(bName); U(0); U(0); U(0); U(item); End(c);

c = Begin("SOND"); U(2); var s1 = Slot(); var s2 = Slot();
Patch(s1, ms.Position); U(sName == 0 ? 0 : xName); U(0x65); U(type); U(file); U(0); U(0); U(0); U(0); U(0);
Patch(s2, ms.Position); U(mName); U(0x64); U(type); U(file); U(0); U(0); U(0); U(0); U(-1 & 0xFFFFFFFFL); End(c);

c = Begin("TXTR"); U(1); var tx = Slot(); Patch(tx, ms.Position); U(0); var data = Slot();
Patch(data, ms.Position);
var png = new byte[] { 0x89,0x50,0x4E,0x47,13,10,26,10, 0,0,0,0, (byte)'I',(byte)'E',(byte)'N',(byte)'D', 0xAE,0x42,0x60,0x82 };
w.Write(png); End(c);

c = Begin("AUDO"); U(1); var au = Slot(); Patch(au, ms.Position); U(4); w.Write(Encoding.ASCII.GetBytes("OggS")); End(c);
End(form);

var bytes = ms.ToArray();
var d = new GameMakerData(new MemoryStream(bytes));
void Check(bool ok, string what) { if (!ok) throw new Exception("FAIL " + what); Console.WriteLine("ok  " + what); }
Check(d.BytecodeVersion == 16, "bytecode version");
Check(d.Sprites.Single().Name == "annew_idle" && d.Sprites[0].Frames.Count == 2, "sprite with two frames");
Check(d.Backgrounds.Single().Name == "bg_bar", "background");
Check(d.Sounds[0].IsInAudioChunk && !d.Sounds[1].IsInAudioChunk && d.Sounds[1].File == "mus_test.ogg", "embedded vs streamed sound");
Check(d.Pages.Single() is { Length: 20 }, "PNG page bounds");
Check(Encoding.ASCII.GetString(bytes, (int)d.Audio[0].Offset, d.Audio[0].Length) == "OggS", "audio blob");
var page = new byte[4 * 4 * 4]; for (int i = 0; i < page.Length; i++) page[i] = (byte)i;
var f = GameMakerData.Compose(page, 4, 4, d.Sprites[0].Frames[0], out var fw, out var fh);
Check(fw == 4 && fh == 4 && f[(1 * 4 + 1) * 4] == page[1 * 4] && f[(2 * 4 + 2) * 4] == page[(1 * 4 + 2) * 4] && f[0] == 0 && f[^1] == 0, "frame cut and placed");

// Damaged input must fail cleanly, not hang or crash in odd ways.
var rng = new Random(1); int rejected = 0;
for (int n = 0; n < 3000; n++)
{
	var bad = (byte[])bytes.Clone();
	for (int k = 0; k < 4; k++) bad[rng.Next(8, bad.Length)] = (byte)rng.Next(256);
	try { new GameMakerData(new MemoryStream(bad)); }
	catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { rejected++; }
}
Check(true, $"3000 corrupted files, {rejected} rejected cleanly");

var img = new byte[4 * 3 * 4];
img[(1 * 4 + 1) * 4 + 3] = 255; img[(2 * 4 + 2) * 4 + 3] = 255; img[3] = 20;
var t = GameMakerData.Trim(img, 4, 3, out var tw, out var th);
Check(tw == 2 && th == 2 && t[3] == 255 && t[7] == 0 && t[15] == 255, "trim to opaque pixels");
Check(GameMakerData.Trim(new byte[16], 2, 2, out _, out _) is null, "blank frame gives nothing");
