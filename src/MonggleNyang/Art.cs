// 몽글냥 픽셀아트 렌더러.
// 그림 파일 없이 코드로 고양이를 그려요. 32x32 캔버스에 부위(꼬리, 다리, 몸, 머리)를
// 차례로 칠하고, 부위마다 1픽셀 외곽선을 자동으로 둘러서 귀여운 도트 느낌을 냅니다.
// 이 파일은 System.Drawing 없이 동작해서 미리보기 도구에서도 같이 씁니다.
using System;
using System.Collections.Generic;

namespace MonggleNyang
{
    public enum Pose { Stand, Walk, Sit, Loaf, Jump, Dangle, Fall, Eat }
    public enum Eyes { Open, Closed, Happy, Sparkle, Squeeze, Sad }
    public enum Ears { Normal, Perk, Down }
    public enum Mouth { Cat, Open, Small }
    public enum Pattern { Solid, Tabby, Calico, Tuxedo, Point }

    /// <summary>펫의 겉모습: 품종(털 무늬)과 입은 옷.</summary>
    public sealed class Look
    {
        public string Species = "cat";
        public string Breed = "cheese";
        public string Head = "";
        public string Face = "";
        public string Neck = "";

        public Look Clone()
        {
            return new Look { Species = Species, Breed = Breed, Head = Head, Face = Face, Neck = Neck };
        }
    }

    /// <summary>한 장면(프레임)의 자세와 표정.</summary>
    public struct Frame
    {
        public Pose Pose;
        public Eyes Eyes;
        public Ears Ears;
        public Mouth Mouth;
        public int Leg;     // 걷기 다리 단계 0~3
        public int Tail;    // 꼬리 흔들기 0~1
        public bool Tear;
        public bool Bowl;   // 밥그릇 보이기
        public bool NoBlush;

        public static Frame Of(Pose p, Eyes e = Eyes.Open, Ears ears = Ears.Normal, Mouth m = Mouth.Cat)
        {
            return new Frame { Pose = p, Eyes = e, Ears = ears, Mouth = m };
        }
    }

    public sealed class Breed
    {
        public string Id, Name, Desc;
        public int Price;
        public Pattern Pattern;
        public uint Base, Light, Dark, Dark2, Outline, Eye, Inner;

        public Breed(string id, string name, int price, Pattern pattern, uint bas, uint light, uint dark, uint outline, uint eye, string desc, uint dark2 = 0)
        {
            Id = id; Name = name; Price = price; Pattern = pattern; Base = bas; Light = light; Dark = dark;
            Outline = outline; Eye = eye; Desc = desc; Dark2 = dark2 == 0 ? dark : dark2; Inner = 0xFFFFA6BEu;
        }
    }

    public sealed class Outfit
    {
        public string Id, Name, Slot; // slot: head / face / neck
        public int Price;
        public int Dx, Dy;            // 머리 기준 위치
        public string[] Rows;
        public bool Outline, HideEars;

        public Outfit(string id, string name, string slot, int price, int dx, int dy, bool outline, bool hideEars, params string[] rows)
        {
            Id = id; Name = name; Slot = slot; Price = price; Dx = dx; Dy = dy; Outline = outline; HideEars = hideEars; Rows = rows;
        }
    }

    public static class Catalog
    {
        public static readonly List<Breed> Breeds = new List<Breed>
        {
            new Breed("cheese",   "치즈냥",     0,   Pattern.Tabby,  0xFFF5A85Fu, 0xFFFFE6C4u, 0xFFDB7B2Eu, 0xFF6B3A1Eu, 0xFF2B1D1Du, "햇살처럼 노란 줄무늬. 먹는 걸 제일 좋아해요."),
            new Breed("mackerel", "고등어냥",   60,  Pattern.Tabby,  0xFFA3A8AEu, 0xFFEDEDEDu, 0xFF5B6168u, 0xFF33363Bu, 0xFF2B1D1Du, "회색 줄무늬 신사. 은근히 장난꾸러기예요."),
            new Breed("calico",   "삼색냥",     100, Pattern.Calico, 0xFFFFF9F0u, 0xFFFFFFFFu, 0xFFF5A85Fu, 0xFF5A4A42u, 0xFF2B1D1Du, "하양, 주황, 까망 삼색 무늬. 행운의 고양이!", 0xFF4A4040u),
            new Breed("tuxedo",   "턱시도냥",   80,  Pattern.Tuxedo, 0xFF3C3C47u, 0xFFFFFFFFu, 0xFF3C3C47u, 0xFF15151Bu, 0xFFFFD84Au, "하얀 셔츠를 입은 것 같은 멋쟁이."),
            new Breed("black",    "까망냥",     70,  Pattern.Solid,  0xFF34303Du, 0xFF4A4555u, 0xFF34303Du, 0xFF121016u, 0xFFFFD84Au, "밤하늘처럼 까만 털에 노란 눈."),
            new Breed("white",    "하양냥",     70,  Pattern.Solid,  0xFFFFFFFFu, 0xFFF3F0F7u, 0xFFFFFFFFu, 0xFF8A8295u, 0xFF4A8FE0u, "눈처럼 하얀 털에 파란 눈."),
            new Breed("siamese",  "샴냥",       120, Pattern.Point,  0xFFF7EAD6u, 0xFFFFF6EAu, 0xFF6B4A3Au, 0xFF4A3428u, 0xFF4A8FE0u, "얼굴과 발끝이 초코색인 우아한 고양이."),
            new Breed("russian",  "러시안블루", 120, Pattern.Solid,  0xFF8E9DB2u, 0xFFAAB7C8u, 0xFF7A889Cu, 0xFF3D4656u, 0xFF5CC46Au, "은빛 파란 털과 초록 눈. 수줍음이 많아요."),
        };

        public static readonly List<Outfit> Outfits = new List<Outfit>
        {
            new Outfit("ribbon", "빨간 리본", "head", 30, 10, -3, true, false,
                "RR.RR",
                "RRrRR",
                "RR.RR"),
            new Outfit("flower", "꽃 머리핀", "head", 25, 11, -3, true, false,
                ".P.",
                "PYP",
                ".P."),
            new Outfit("crown", "반짝 왕관", "head", 200, 4, -4, true, false,
                "Y..Y..Y",
                "YY.Y.YY",
                "YYYYYYY",
                "YRYBYRY"),
            new Outfit("straw", "밀짚모자", "head", 80, -1, -5, true, true,
                "....SSSSSSSSS....",
                "....SSSSSSSSS....",
                "....RRRRRRRRR....",
                "SSSSSSSSSSSSSSSSS"),
            new Outfit("santa", "산타 모자", "head", 90, 2, -7, true, true,
                ".........WW",
                "......RRRWW",
                ".....RRRR..",
                "....RRRRRR.",
                "..RRRRRRRR.",
                ".RRRRRRRRRR",
                "WWWWWWWWWWW"),
            new Outfit("wizard", "마법사 모자", "head", 130, 1, -9, true, true,
                "........V....",
                ".......VV....",
                "......VVV....",
                ".....VVYVV...",
                ".....VVVVV...",
                "....VVVVVV...",
                "...VVVVYVVV..",
                "..VVVVVVVVVV.",
                "vvvvvvvvvvvvv"),
            new Outfit("frog", "개구리 모자", "head", 110, 1, -4, true, true,
                ".GGG.....GGG.",
                ".GWK.....GWK.",
                "GGGGGGGGGGGGG",
                "GGGGGGGGGGGGG"),
            new Outfit("glasses", "동글 안경", "face", 50, 3, 3, false, false,
                "bbbb.bbbb",
                "b..bbb..b",
                "b..b.b..b",
                "b..b.b..b",
                "bbbb.bbbb"),
            new Outfit("shades", "선글라스", "face", 70, 3, 4, false, false,
                "KKKKKKKKK",
                "KWKKKKWKK",
                "KKKK.KKKK"),
            new Outfit("bell", "방울 목걸이", "neck", 35, 3, 11, false, false,
                "rRRRRRRRr",
                "...yYy...",
                "...YYY...",
                "....y...."),
            new Outfit("bowtie", "나비넥타이", "neck", 40, 5, 11, true, false,
                "BB.BB",
                "BBbBB",
                "BB.BB"),
            new Outfit("scarf", "포근 목도리", "neck", 60, 2, 10, false, false,
                "RWRWRWRWRWR",
                "rRWRWRWRWRr",
                "........RW.",
                "........WR."),
        };

        public static Breed GetBreed(string id)
        {
            foreach (var b in Breeds) if (b.Id == id) return b;
            return Breeds[0];
        }

        public static Outfit GetOutfit(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            foreach (var o in Outfits) if (o.Id == id) return o;
            return null;
        }

        public static uint OutfitColor(char c)
        {
            switch (c)
            {
                case 'R': return 0xFFE8505Bu;
                case 'r': return 0xFFA82E3Au;
                case 'W': return 0xFFFFFFFFu;
                case 'Y': return 0xFFFFD23Fu;
                case 'y': return 0xFFC99A10u;
                case 'P': return 0xFFFF8FB1u;
                case 'G': return 0xFF7BD16Bu;
                case 'g': return 0xFF3E9A47u;
                case 'B': return 0xFF5B8DEFu;
                case 'b': return 0xFF2F55B0u;
                case 'K': return 0xFF2A2A33u;
                case 'S': return 0xFFF2D27Au;
                case 's': return 0xFFD4A94Au;
                case 'V': return 0xFF9670F0u;
                case 'v': return 0xFF6448C4u;
                default: return 0;
            }
        }
    }

    public static class Renderer
    {
        public const int W = 32, H = 32;
        const byte P_TAIL = 1, P_LEG = 2, P_BODY = 3, P_HEAD = 4, P_EAR_IN = 5, P_BOWL = 6;

        static readonly byte[] mask = new byte[W * H];
        static readonly uint[] buf = new uint[W * H];

        // 지금 그리는 부위의 기준 좌표
        static int hx, hy, bl, bt, br, bb;
        static Breed breed;

        public const uint Blush = 0xFFFF9BB3u;
        public const uint Nose = 0xFFFF7A9Cu;
        public const uint Tongue = 0xFFFF7A9Cu;
        public const uint TearC = 0xFF7EC8FFu;

        /// <summary>그려서 px(ARGB, 32x32)에 넣어요. 왼쪽을 보면 좌우를 뒤집어요.</summary>
        public static void Render(uint[] px, Look look, Frame f, bool faceLeft)
        {
            lock (buf)
            {
                Array.Clear(buf, 0, buf.Length);
                breed = Catalog.GetBreed(look.Breed);
                var head = Catalog.GetOutfit(look.Head);
                bool hideEars = head != null && head.HideEars;

                Layout(f.Pose, f.Pose == Pose.Eat);

                // 1. 꼬리
                Clear(); Tail(f); Paint(P_TAIL);
                // 2. 다리
                Clear(); Legs(f); Paint(P_LEG);
                // 3. 몸
                Clear(); Body(f.Pose); Paint(P_BODY);
                // 잠잘 때는 꼬리를 몸 앞으로 말아요
                if (f.Pose == Pose.Loaf) { Clear(); LoafTail(f.Tail); Paint(P_TAIL); }
                // 4. 머리 + 귀
                Clear(); HeadShape(f.Ears, hideEars); Paint(P_HEAD);
                // 5. 얼굴
                Face(f);
                // 6. 옷
                DrawOutfit(Catalog.GetOutfit(look.Neck));
                DrawOutfit(Catalog.GetOutfit(look.Face));
                DrawOutfit(head);
                // 7. 밥그릇
                if (f.Bowl) { Clear(); RoundRect(23, 27, 30, 30, 1); Paint(P_BOWL); }

                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                        px[y * W + x] = buf[y * W + (faceLeft ? W - 1 - x : x)];
            }
        }

        static void Layout(Pose p, bool eat)
        {
            switch (p)
            {
                case Pose.Sit: case Pose.Eat:
                    hx = 14; hy = eat ? 11 : 8; bl = 9; bt = 15; br = 21; bb = 27; break;
                case Pose.Loaf:
                    hx = 15; hy = 14; bl = 3; bt = 20; br = 25; bb = 30; break;
                case Pose.Dangle: case Pose.Fall:
                    hx = 9; hy = 5; bl = 11; bt = 16; br = 21; bb = 27; break;
                default:
                    hx = 14; hy = 9; bl = 6; bt = 18; br = 22; bb = 26; break;
            }
        }

        static void Clear() { Array.Clear(mask, 0, mask.Length); }

        static void Set(int x, int y, byte v = 1)
        {
            if (x >= 0 && y >= 0 && x < W && y < H) mask[y * W + x] = v;
        }

        static void Rect(int x0, int y0, int x1, int y1)
        {
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) Set(x, y);
        }

        static void RoundRect(int x0, int y0, int x1, int y1, int r)
        {
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    int cx = x < x0 + r ? x0 + r : (x > x1 - r ? x1 - r : x);
                    int cy = y < y0 + r ? y0 + r : (y > y1 - r ? y1 - r : y);
                    int dx = x - cx, dy = y - cy;
                    if (dx * dx + dy * dy <= r * r + r / 2) Set(x, y);
                }
        }

        static void Leg(int x, int y0, int y1) { Rect(x, y0, x + 1, y1); }

        static void Thick(int[] pts)
        {
            for (int i = 0; i + 1 < pts.Length; i += 2) Rect(pts[i], pts[i + 1], pts[i] + 1, pts[i + 1] + 1);
        }

        /// <summary>마스크를 털색으로 칠하고, 바깥 테두리에 외곽선을 둘러요.</summary>
        static void Paint(byte part)
        {
            uint outline = part == P_BOWL ? 0xFF7A3B3Bu : breed.Outline;
            for (int y = 0; y < H; y++)
                for (int x = 0; x < W; x++)
                {
                    int i = y * W + x;
                    if (mask[i] != 0)
                        buf[i] = mask[i] == 2 ? breed.Inner : ColorAt(part, x, y);
                    else if ((x > 0 && mask[i - 1] != 0) || (x < W - 1 && mask[i + 1] != 0) ||
                             (y > 0 && mask[i - W] != 0) || (y < H - 1 && mask[i + W] != 0))
                        buf[i] = outline;
                }
        }

        static uint ColorAt(byte part, int x, int y)
        {
            var b = breed;
            switch (part)
            {
                case P_BOWL:
                    if (y == 27) return 0xFFB5733Au;            // 밥
                    return y == 29 ? 0xFFFFFFFFu : 0xFFE86A6Au;  // 빨간 그릇 + 흰 줄
                case P_TAIL:
                    switch (b.Pattern)
                    {
                        case Pattern.Tabby: return ((x + y) % 3 == 0) ? b.Dark : b.Base;
                        case Pattern.Calico: return b.Dark;
                        case Pattern.Point: return b.Dark;
                        default: return b.Base;
                    }
                case P_LEG:
                    if (b.Pattern == Pattern.Tuxedo && y >= 29) return b.Light;
                    if (b.Pattern == Pattern.Point && y >= 28) return b.Dark;
                    return b.Pattern == Pattern.Calico ? b.Base : b.Base;
                case P_BODY:
                    switch (b.Pattern)
                    {
                        case Pattern.Tabby:
                            if (y < bt + 4 && (x - bl) % 3 == 1) return b.Dark;
                            break;
                        case Pattern.Calico:
                            if (y < bt + 5 && x < bl + 6) return b.Dark;
                            if (y < bt + 4 && x > bl + 9 && x < bl + 15) return b.Dark2;
                            return b.Base;
                        case Pattern.Tuxedo:
                            if (x >= br - 6 && y >= bt + 2) return b.Light;
                            return b.Base;
                    }
                    if (y >= bb - 1) return b.Light;
                    return b.Base;
                case P_HEAD:
                    switch (b.Pattern)
                    {
                        case Pattern.Tabby:
                            if ((y == hy || y == hy + 1) && (x == hx + 5 || x == hx + 7 || x == hx + 9)) return b.Dark;
                            if ((y == hy + 5 || y == hy + 7) && (x == hx + 1 || x == hx + 13)) return b.Dark;
                            if (y >= hy + 7 && x >= hx + 4 && x <= hx + 10) return b.Light;
                            return b.Base;
                        case Pattern.Calico:
                            if (y < hy + 4 && x < hx + 6) return b.Dark;
                            if (y < hy + 4 && x > hx + 9) return b.Dark2;
                            return b.Base;
                        case Pattern.Tuxedo:
                            if (y >= hy + 7 && x >= hx + 4 && x <= hx + 10) return b.Light;
                            if (x == hx + 7 && y >= hy + 2) return b.Light;
                            return b.Base;
                        case Pattern.Point:
                            if (y < hy) return b.Dark;
                            int dx = x - (hx + 7), dy = y - (hy + 8);
                            if (dx * dx + dy * dy <= 10) return b.Dark;
                            return b.Base;
                    }
                    return b.Base;
            }
            return b.Base;
        }

        static void Tail(Frame f)
        {
            int t = f.Tail & 1;
            switch (f.Pose)
            {
                case Pose.Loaf: return; // 몸 앞으로 따로 그려요
                case Pose.Sit: case Pose.Eat:
                    Thick(t == 0
                        ? new[] { 8, 28, 6, 29, 4, 29, 3, 28, 2, 27, 2, 26, 2, 25 }
                        : new[] { 8, 28, 6, 29, 4, 29, 3, 28, 2, 27, 2, 26, 3, 25 });
                    return;
                case Pose.Dangle: case Pose.Fall:
                    Thick(t == 0
                        ? new[] { 15, 26, 15, 27, 14, 28, 14, 29 }
                        : new[] { 15, 26, 16, 27, 16, 28, 17, 29 });
                    return;
                default:
                    Thick(t == 0
                        ? new[] { 5, 20, 4, 19, 3, 18, 3, 17, 3, 16, 3, 15, 4, 14, 5, 13 }
                        : new[] { 5, 20, 4, 19, 3, 18, 2, 17, 2, 16, 2, 15, 2, 14, 3, 13 });
                    return;
            }
        }

        static void LoafTail(int t)
        {
            Thick((t & 1) == 0
                ? new[] { 4, 28, 6, 29, 8, 29, 10, 29, 12, 29, 14, 28 }
                : new[] { 4, 28, 6, 29, 8, 29, 10, 29, 12, 29, 14, 29, 15, 28 });
        }

        static void Legs(Frame f)
        {
            switch (f.Pose)
            {
                case Pose.Stand:
                    Leg(7, 26, 30); Leg(10, 26, 30); Leg(17, 26, 30); Leg(20, 26, 30); return;
                case Pose.Walk:
                    switch (f.Leg & 3)
                    {
                        case 1: Leg(6, 26, 30); Leg(11, 26, 29); Leg(16, 26, 30); Leg(21, 26, 29); return;
                        case 3: Leg(8, 26, 29); Leg(9, 26, 30); Leg(18, 26, 29); Leg(19, 26, 30); return;
                        default: Leg(7, 26, 30); Leg(10, 26, 30); Leg(17, 26, 30); Leg(20, 26, 30); return;
                    }
                case Pose.Jump:
                    Rect(4, 24, 5, 27); Rect(3, 27, 4, 28); Leg(8, 25, 29);
                    Leg(19, 25, 29); Rect(22, 24, 23, 27); Rect(23, 27, 24, 28); return;
                case Pose.Sit: case Pose.Eat:
                    Leg(17, 24, 30); Leg(20, 24, 30); return;
                case Pose.Dangle:
                    Leg(9, 17, 22); Leg(21, 17, 22); Leg(12, 26, 30); Leg(18, 26, 30); return;
                case Pose.Fall:
                    Leg(6, 12, 17); Leg(24, 12, 17); Leg(11, 26, 30); Leg(19, 26, 30); return;
            }
        }

        static void Body(Pose p)
        {
            switch (p)
            {
                case Pose.Sit: case Pose.Eat:
                    RoundRect(9, 15, 21, 27, 4); RoundRect(7, 21, 15, 30, 3); return;
                case Pose.Loaf:
                    RoundRect(3, 20, 25, 30, 4); return;
                case Pose.Dangle: case Pose.Fall:
                    RoundRect(11, 16, 21, 27, 3); return;
                default:
                    RoundRect(6, 18, 22, 26, 3); return;
            }
        }

        static void HeadShape(Ears ears, bool hideEars)
        {
            RoundRect(hx, hy, hx + 14, hy + 11, 4);
            if (hideEars) return;
            int[,] rows;
            switch (ears)
            {
                case Ears.Perk: // 쫑긋! 더 길게
                    rows = new int[,] { { -5, 2, 2 }, { -4, 2, 3 }, { -3, 1, 3 }, { -2, 1, 4 }, { -1, 1, 5 } }; break;
                case Ears.Down: // 축 처진 귀
                    rows = new int[,] { { -2, 0, 2 }, { -1, 0, 4 } }; break;
                default:
                    rows = new int[,] { { -4, 2, 2 }, { -3, 2, 3 }, { -2, 1, 4 }, { -1, 1, 5 } }; break;
            }
            for (int i = 0; i < rows.GetLength(0); i++)
            {
                int y = hy + rows[i, 0];
                for (int dx = rows[i, 1]; dx <= rows[i, 2]; dx++)
                {
                    Set(hx + dx, y);
                    Set(hx + 14 - dx, y);
                }
            }
            // 귀 안쪽 분홍
            if (ears != Ears.Down)
            {
                Set(hx + 2, hy - 2, 2); Set(hx + 12, hy - 2, 2);
                Set(hx + 2, hy - 1, 2); Set(hx + 3, hy - 1, 2);
                Set(hx + 12, hy - 1, 2); Set(hx + 11, hy - 1, 2);
            }
        }

        static void Px(int x, int y, uint c)
        {
            if (x >= 0 && y >= 0 && x < W && y < H) buf[y * W + x] = c;
        }

        static void Face(Frame f)
        {
            uint dark = breed.Pattern == Pattern.Solid && breed.Id == "black" ? 0xFF100E14u : 0xFF2B1D1Du;
            uint lineC = breed.Id == "black" || breed.Id == "tuxedo" ? 0xFFFFD84Au : dark;
            uint eye = breed.Eye;
            int lx = hx + 4, rx = hx + 9, ey = hy + 4;

            switch (f.Eyes)
            {
                case Eyes.Open:
                case Eyes.Sparkle:
                    for (int y = 0; y < 3; y++) { Px(lx, ey + y, eye); Px(lx + 1, ey + y, eye); Px(rx, ey + y, eye); Px(rx + 1, ey + y, eye); }
                    if (eye != 0xFF2B1D1Du) { Px(lx, ey + 2, dark); Px(lx + 1, ey + 2, dark); Px(rx, ey + 2, dark); Px(rx + 1, ey + 2, dark); }
                    Px(lx + 1, ey, 0xFFFFFFFFu); Px(rx + 1, ey, 0xFFFFFFFFu);
                    if (f.Eyes == Eyes.Sparkle) { Px(lx, ey + 2, 0xFFFFFFFFu); Px(rx, ey + 2, 0xFFFFFFFFu); }
                    break;
                case Eyes.Closed:
                    Px(lx, ey + 2, lineC); Px(lx + 1, ey + 2, lineC); Px(rx, ey + 2, lineC); Px(rx + 1, ey + 2, lineC);
                    Px(lx - 1, ey + 1, lineC); Px(rx + 2, ey + 1, lineC);
                    break;
                case Eyes.Happy:
                    Px(hx + 3, ey + 2, lineC); Px(hx + 4, ey + 1, lineC); Px(hx + 5, ey + 1, lineC); Px(hx + 6, ey + 2, lineC);
                    Px(hx + 8, ey + 2, lineC); Px(hx + 9, ey + 1, lineC); Px(hx + 10, ey + 1, lineC); Px(hx + 11, ey + 2, lineC);
                    break;
                case Eyes.Squeeze:
                    Px(hx + 4, ey, lineC); Px(hx + 5, ey + 1, lineC); Px(hx + 4, ey + 2, lineC);
                    Px(hx + 10, ey, lineC); Px(hx + 9, ey + 1, lineC); Px(hx + 10, ey + 2, lineC);
                    break;
                case Eyes.Sad:
                    for (int y = 1; y < 3; y++) { Px(lx, ey + y, eye); Px(lx + 1, ey + y, eye); Px(rx, ey + y, eye); Px(rx + 1, ey + y, eye); }
                    Px(lx + 1, ey + 1, 0xFFFFFFFFu); Px(rx + 1, ey + 1, 0xFFFFFFFFu);
                    Px(lx - 1, ey, lineC); Px(rx + 2, ey, lineC);
                    break;
            }
            if (f.Tear) { Px(lx, ey + 3, TearC); Px(lx, ey + 4, TearC); }

            if (!f.NoBlush && f.Eyes != Eyes.Sad)
            {
                Px(hx + 2, hy + 7, Blush); Px(hx + 3, hy + 7, Blush);
                Px(hx + 11, hy + 7, Blush); Px(hx + 12, hy + 7, Blush);
            }

            Px(hx + 7, hy + 7, Nose);
            switch (f.Mouth)
            {
                case Mouth.Cat:
                    Px(hx + 7, hy + 8, lineC); Px(hx + 6, hy + 9, lineC); Px(hx + 8, hy + 9, lineC);
                    break;
                case Mouth.Small:
                    Px(hx + 7, hy + 8, lineC); Px(hx + 7, hy + 9, lineC);
                    break;
                case Mouth.Open:
                    Px(hx + 6, hy + 8, lineC); Px(hx + 7, hy + 8, lineC); Px(hx + 8, hy + 8, lineC);
                    Px(hx + 6, hy + 9, lineC); Px(hx + 7, hy + 9, Tongue); Px(hx + 8, hy + 9, lineC);
                    Px(hx + 7, hy + 10, lineC);
                    break;
            }
        }

        static void DrawOutfit(Outfit o)
        {
            if (o == null) return;
            int ox = hx + o.Dx, oy = hy + o.Dy;
            if (o.Outline)
            {
                Clear();
                for (int r = 0; r < o.Rows.Length; r++)
                    for (int c = 0; c < o.Rows[r].Length; c++)
                        if (o.Rows[r][c] != '.') Set(ox + c, oy + r);
                for (int y = 0; y < H; y++)
                    for (int x = 0; x < W; x++)
                    {
                        int i = y * W + x;
                        if (mask[i] == 0 && ((x > 0 && mask[i - 1] != 0) || (x < W - 1 && mask[i + 1] != 0) ||
                                             (y > 0 && mask[i - W] != 0) || (y < H - 1 && mask[i + W] != 0)))
                            buf[i] = 0xFF3A2A2Au;
                    }
            }
            for (int r = 0; r < o.Rows.Length; r++)
                for (int c = 0; c < o.Rows[r].Length; c++)
                {
                    uint col = Catalog.OutfitColor(o.Rows[r][c]);
                    if (col != 0) Px(ox + c, oy + r, col);
                }
        }

        // ---------- 작은 효과 스프라이트 ----------
        public static readonly string[] Heart = {
            ".RR.RR.",
            "RRRRRRR",
            "RRRRRRR",
            ".RRRRR.",
            "..RRR..",
            "...R...",
        };
        public static readonly string[] Note = {
            "..KKK",
            "..K.K",
            "..K..",
            "KKK..",
            "KKK..",
        };
        public static readonly string[] Bang = {
            "YY", "YY", "YY", "YY", "..", "YY",
        };
        public static readonly string[] Sparkle = {
            "..W..",
            "..W..",
            "WWWWW",
            "..W..",
            "..W..",
        };
        public static readonly string[] Bubble = {
            ".BBB.",
            "BwwBB",
            "BwBBB",
            "BBBBB",
            ".BBB.",
        };
        public static readonly string[] Yarn = {
            ".PPP.",
            "PPpPP",
            "PpPPP",
            "PPPpP",
            ".PPP.",
        };
        public static readonly string[] Coin = {
            ".yyy.",
            "yYYYy",
            "yYyYy",
            "yYYYy",
            ".yyy.",
        };
        public static readonly string[] Zz = {
            "KKKK",
            "..K.",
            ".K..",
            "KKKK",
        };

        public static uint EffectColor(char c)
        {
            switch (c)
            {
                case 'R': return 0xFFFF5C8Au;
                case 'K': return 0xFF5B4A7Au;
                case 'Y': return 0xFFFFB020u;
                case 'W': return 0xFFFFF27Au;
                case 'B': return 0xFFA8DCFFu;
                case 'P': return 0xFFFF9FC6u;
                case 'p': return 0xFFE0609Au;
                case 'y': return 0xFFC98A10u;
                case 'w': return 0xFFFFFFFFu;
                default: return Catalog.OutfitColor(c);
            }
        }
    }
}
