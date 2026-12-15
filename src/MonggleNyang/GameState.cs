using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MonggleNyang
{
    /// <summary>다른 사람이 공유한 펫 (pets/*.json 한 개).</summary>
    public sealed class FriendPet
    {
        public string Id = "", Name = "", Owner = "", Message = "", Created = "";
        public Look Look = new Look();

        public Dictionary<string, object> ToJson()
        {
            return new Dictionary<string, object>
            {
                { "id", Id }, { "name", Name }, { "owner", Owner }, { "message", Message },
                { "species", Look.Species }, { "breed", Look.Breed },
                { "outfit", new Dictionary<string, object> { { "head", Look.Head }, { "face", Look.Face }, { "neck", Look.Neck } } },
                { "created", Created }, { "app", "monggle-nyang" }, { "version", 1.0 },
            };
        }

        public static FriendPet FromJson(object o, string fallbackId)
        {
            var p = new FriendPet
            {
                Id = Json.S(o, "id", fallbackId),
                Name = Clip(Json.S(o, "name", "이름없는 냥"), 12),
                Owner = Clip(Json.S(o, "owner", "?"), 39),
                Message = Clip(Json.S(o, "message", ""), 40),
                Created = Clip(Json.S(o, "created", ""), 10),
            };
            p.Look.Species = Json.S(o, "species", "cat");
            p.Look.Breed = Json.S(o, "breed", "cheese");
            var outfit = Json.O(o, "outfit");
            p.Look.Head = Json.S(outfit, "head");
            p.Look.Face = Json.S(outfit, "face");
            p.Look.Neck = Json.S(outfit, "neck");
            if (string.IsNullOrEmpty(p.Id)) p.Id = fallbackId;
            return p;
        }

        static string Clip(string s, int n)
        {
            s = (s ?? "").Replace("\n", " ").Replace("\r", " ");
            return s.Length > n ? s.Substring(0, n) : s;
        }
    }

    public enum Stat { Hunger, Fun, Clean, Energy }

    /// <summary>키우기 데이터와 규칙 (수치 감소, 코인, 저장).</summary>
    public sealed class GameState
    {
        // ---- 저장되는 값 ----
        public string PetName = "몽글이";
        public Look Look = new Look();
        public double Hunger = 85, Fun = 85, Clean = 85, Energy = 85;
        public int Coins = 30;
        public string Difficulty = "normal";
        public bool SoundOn = true;
        public int Volume = 60;
        public int Scale = 3;
        public bool AutoStart = true;
        public bool Asleep;
        public List<string> OwnedItems = new List<string>();
        public List<string> OwnedBreeds = new List<string> { "cheese" };
        public List<FriendPet> Friends = new List<FriendPet>();
        public DateTime LastTickUtc = DateTime.UtcNow;
        public string LastDaily = "", LastShareDay = "", CareCoinDay = "";
        public int CareCoinsToday, TotalShares;
        public double CareMinutes;
        public string GitHubLogin = "";
        public string GitHubTokenProtected = "";
        public bool FirstRun = true;

        // ---- 실행 중에만 쓰는 값 ----
        public event Action Changed;
        /// <summary>펫이 말풍선으로 알려줄 말 (텍스트, 코인 획득 여부).</summary>
        public event Action<string, bool> Say;
        public event Action<string> Action;   // "feed", "play", "bath", "sleep", "wake" ...
        double coinTimer;
        DateTime lastSave = DateTime.MinValue;
        bool dirty;

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MonggleNyang"); }
        }
        static string FilePath { get { return Path.Combine(Dir, "save.json"); } }

        public double Get(Stat s)
        {
            switch (s) { case Stat.Hunger: return Hunger; case Stat.Fun: return Fun; case Stat.Clean: return Clean; default: return Energy; }
        }

        void Set(Stat s, double v)
        {
            v = Math.Max(0, Math.Min(100, v));
            switch (s) { case Stat.Hunger: Hunger = v; break; case Stat.Fun: Fun = v; break; case Stat.Clean: Clean = v; break; default: Energy = v; break; }
        }

        public double Average { get { return (Hunger + Fun + Clean + Energy) / 4; } }
        public bool IsSad { get { return Hunger < 20 || Fun < 20 || Clean < 20; } }

        /// <summary>시간당 줄어드는 양: 포만감, 기분, 청결, 에너지.</summary>
        double[] Rates
        {
            get
            {
                switch (Difficulty)
                {
                    case "easy": return new double[] { 3, 3, 2, 3 };
                    case "hard": return new double[] { 12, 12, 8, 9 };
                    default: return new double[] { 6, 6, 4, 5 };
                }
            }
        }

        public static string DifficultyName(string d)
        {
            return d == "easy" ? "쉬움" : d == "hard" ? "어려움" : "보통";
        }

        /// <summary>시간이 흐른 만큼 수치를 줄여요. 앱이 꺼져 있던 시간은 절반만 줄고, 5 아래로는 안 내려가요.</summary>
        public void Tick(DateTime nowUtc, bool offline = false)
        {
            double hours = (nowUtc - LastTickUtc).TotalHours;
            LastTickUtc = nowUtc;
            if (hours <= 0) return;
            if (hours > 48) hours = 48;
            var r = Rates;
            double k = offline ? 0.5 : (Asleep ? 0.5 : 1);
            double floor = offline ? 5 : 0;
            Hunger = Math.Max(Math.Min(Hunger, floor), Hunger - r[0] * hours * k);
            Fun = Math.Max(Math.Min(Fun, floor), Fun - r[1] * hours * k);
            Clean = Math.Max(Math.Min(Clean, floor), Clean - r[2] * hours * k);
            if (Asleep || offline)
                Energy = Math.Min(100, Energy + 30 * hours);
            else
                Energy = Math.Max(0, Energy - r[3] * hours);

            if (Asleep && Energy >= 100) { Asleep = false; Fire("wake"); Talk("잘 잤다옹!", false); }

            if (!offline)
            {
                CareMinutes += hours * 60;
                coinTimer += hours * 60;
                if (coinTimer >= 10)
                {
                    coinTimer = 0;
                    if (Average >= 60) { Coins += 1; Talk("잘 돌봐줘서 +1 코인!", true); }
                }
            }
            dirty = true;
            Raise();
        }

        public void DailyBonus()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (LastDaily == today) return;
            LastDaily = today;
            Coins += 10;
            Talk("오늘도 왔다옹! +10 코인", true);
            dirty = true;
            Raise();
        }

        void CareCoins(double before)
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (CareCoinDay != today) { CareCoinDay = today; CareCoinsToday = 0; }
            if (before < 80 && CareCoinsToday < 40) { Coins += 2; CareCoinsToday += 2; }
        }

        public string LastFood = "kibble";

        /// <summary>밥 주기. food: kibble(무료) fish(5) churu(8)</summary>
        public bool Feed(string food)
        {
            if (Asleep) { Talk("쿨쿨... 자는 중이다옹", false); return false; }
            if (Hunger >= 95) { Talk("배불러옹~", false); return false; }
            int price = food == "fish" ? 5 : food == "churu" ? 8 : 0;
            if (Coins < price) { Talk("코인이 모자라옹...", false); return false; }
            Coins -= price;
            double before = Hunger;
            if (food == "fish") { Set(Stat.Hunger, Hunger + 45); Set(Stat.Fun, Fun + 5); }
            else if (food == "churu") { Set(Stat.Hunger, Hunger + 30); Set(Stat.Fun, Fun + 20); }
            else Set(Stat.Hunger, Hunger + 25);
            CareCoins(before);
            LastFood = food;
            Fire("feed");
            Talk(food == "churu" ? "츄르 최고다옹!!" : food == "fish" ? "생선이다옹!" : "냠냠 맛있다옹!", false);
            Changed0();
            return true;
        }

        public bool Play(string toy)
        {
            if (Asleep) { Talk("쿨쿨... 자는 중이다옹", false); return false; }
            if (Energy < 10) { Talk("너무 졸려옹...", false); return false; }
            if (Fun >= 98) { Talk("이미 신났다옹!", false); return false; }
            double before = Fun;
            Set(Stat.Fun, Fun + (toy == "rod" ? 22 : 15));
            Set(Stat.Energy, Energy - (toy == "rod" ? 8 : 5));
            Set(Stat.Hunger, Hunger - 3);
            CareCoins(before);
            Fire(toy == "rod" ? "play-rod" : "play");
            Talk(toy == "rod" ? "낚싯대 잡을거다옹!" : "털실 굴리기 신난다옹!", false);
            Changed0();
            return true;
        }

        public bool Bath()
        {
            if (Asleep) { Talk("쿨쿨... 자는 중이다옹", false); return false; }
            if (Clean >= 95) { Talk("이미 뽀송뽀송하다옹", false); return false; }
            double before = Clean;
            Set(Stat.Clean, Clean + 45);
            Set(Stat.Fun, Fun - 5);
            CareCoins(before);
            Fire("bath");
            Talk("으앙 물 싫어옹!", false);
            Changed0();
            return true;
        }

        public void Pet()
        {
            if (Asleep) return;
            Set(Stat.Fun, Fun + 1.5);
            dirty = true;
            Raise();
        }

        public void ToggleSleep()
        {
            Asleep = !Asleep;
            Fire(Asleep ? "sleep" : "wake");
            if (!Asleep) Talk("하암~ 일어났다옹", false);
            Changed0();
        }

        public bool Buy(Outfit o)
        {
            if (OwnedItems.Contains(o.Id)) return true;
            if (Coins < o.Price) { Talk("코인이 모자라옹...", false); return false; }
            Coins -= o.Price;
            OwnedItems.Add(o.Id);
            Wear(o);
            return true;
        }

        public void Wear(Outfit o)
        {
            if (o.Slot == "head") Look.Head = Look.Head == o.Id ? "" : o.Id;
            else if (o.Slot == "face") Look.Face = Look.Face == o.Id ? "" : o.Id;
            else Look.Neck = Look.Neck == o.Id ? "" : o.Id;
            Fire("dress");
            Changed0();
        }

        public bool Wearing(Outfit o)
        {
            return Look.Head == o.Id || Look.Face == o.Id || Look.Neck == o.Id;
        }

        public bool UnlockBreed(Breed b)
        {
            if (OwnedBreeds.Contains(b.Id)) { ChangeBreed(b); return true; }
            if (Coins < b.Price) { Talk("코인이 모자라옹...", false); return false; }
            Coins -= b.Price;
            OwnedBreeds.Add(b.Id);
            ChangeBreed(b);
            return true;
        }

        public void ChangeBreed(Breed b)
        {
            Look.Breed = b.Id;
            Fire("dress");
            Talk("새 털옷이다옹!", false);
            Changed0();
        }

        public bool Collect(FriendPet p)
        {
            foreach (var f in Friends) if (f.Id == p.Id) return false;
            Friends.Add(p);
            Coins += 3;
            Talk(p.Name + " 수집! +3 코인", true);
            Changed0();
            return true;
        }

        public void Shared()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            TotalShares++;
            if (LastShareDay != today)
            {
                LastShareDay = today;
                Coins += 30;
                Talk("공유 고마워옹! +30 코인", true);
            }
            else Talk("공유 완료다옹!", false);
            Changed0();
        }

        public void Talk(string s, bool coin)
        {
            var h = Say;
            if (h != null) h(s, coin);
        }

        void Fire(string a)
        {
            var h = Action;
            if (h != null) h(a);
        }

        void Changed0()
        {
            dirty = true;
            Raise();
            SaveSoon();
        }

        public void Raise()
        {
            var h = Changed;
            if (h != null) h();
        }

        public void SaveSoon()
        {
            dirty = true;
            if ((DateTime.UtcNow - lastSave).TotalSeconds > 5) Save();
        }

        public void SaveIfDirty()
        {
            if (dirty) Save();
        }

        // ---------- 저장 / 불러오기 ----------
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var friends = new List<object>();
                foreach (var f in Friends) friends.Add(f.ToJson());
                var d = new Dictionary<string, object>
                {
                    { "petName", PetName }, { "breed", Look.Breed }, { "head", Look.Head }, { "face", Look.Face }, { "neck", Look.Neck },
                    { "hunger", Hunger }, { "fun", Fun }, { "clean", Clean }, { "energy", Energy },
                    { "coins", (double)Coins }, { "difficulty", Difficulty }, { "sound", SoundOn }, { "volume", (double)Volume },
                    { "scale", (double)Scale }, { "autoStart", AutoStart }, { "asleep", Asleep },
                    { "ownedItems", new List<object>(OwnedItems.ConvertAll(x => (object)x)) },
                    { "ownedBreeds", new List<object>(OwnedBreeds.ConvertAll(x => (object)x)) },
                    { "friends", friends },
                    { "lastTick", LastTickUtc.ToString("o") }, { "lastDaily", LastDaily }, { "lastShareDay", LastShareDay },
                    { "careCoinDay", CareCoinDay }, { "careCoinsToday", (double)CareCoinsToday }, { "totalShares", (double)TotalShares },
                    { "careMinutes", CareMinutes }, { "githubLogin", GitHubLogin }, { "githubToken", GitHubTokenProtected },
                    { "firstRun", FirstRun },
                };
                string tmp = FilePath + ".tmp";
                File.WriteAllText(tmp, Json.Write(d, true), new UTF8Encoding(false));
                if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null);
                else File.Move(tmp, FilePath);
                dirty = false;
                lastSave = DateTime.UtcNow;
            }
            catch { }
        }

        public static GameState Load()
        {
            var g = new GameState();
            try
            {
                if (!File.Exists(FilePath)) return g;
                var o = Json.Parse(File.ReadAllText(FilePath, Encoding.UTF8));
                g.PetName = Json.S(o, "petName", g.PetName);
                g.Look.Breed = Json.S(o, "breed", "cheese");
                g.Look.Head = Json.S(o, "head");
                g.Look.Face = Json.S(o, "face");
                g.Look.Neck = Json.S(o, "neck");
                g.Hunger = Json.N(o, "hunger", 80);
                g.Fun = Json.N(o, "fun", 80);
                g.Clean = Json.N(o, "clean", 80);
                g.Energy = Json.N(o, "energy", 80);
                g.Coins = (int)Json.N(o, "coins", 30);
                g.Difficulty = Json.S(o, "difficulty", "normal");
                g.SoundOn = Json.B(o, "sound", true);
                g.Volume = (int)Json.N(o, "volume", 60);
                g.Scale = Math.Max(2, Math.Min(5, (int)Json.N(o, "scale", 3)));
                g.AutoStart = Json.B(o, "autoStart", true);
                g.Asleep = Json.B(o, "asleep", false);
                g.OwnedItems = new List<string>();
                foreach (var x in Json.L(o, "ownedItems")) g.OwnedItems.Add(x as string ?? "");
                g.OwnedBreeds = new List<string>();
                foreach (var x in Json.L(o, "ownedBreeds")) g.OwnedBreeds.Add(x as string ?? "");
                if (!g.OwnedBreeds.Contains("cheese")) g.OwnedBreeds.Add("cheese");
                foreach (var x in Json.L(o, "friends")) g.Friends.Add(FriendPet.FromJson(x, Guid.NewGuid().ToString("N")));
                DateTime t;
                if (DateTime.TryParse(Json.S(o, "lastTick"), null, System.Globalization.DateTimeStyles.RoundtripKind, out t)) g.LastTickUtc = t.ToUniversalTime();
                g.LastDaily = Json.S(o, "lastDaily");
                g.LastShareDay = Json.S(o, "lastShareDay");
                g.CareCoinDay = Json.S(o, "careCoinDay");
                g.CareCoinsToday = (int)Json.N(o, "careCoinsToday");
                g.TotalShares = (int)Json.N(o, "totalShares");
                g.CareMinutes = Json.N(o, "careMinutes");
                g.GitHubLogin = Json.S(o, "githubLogin");
                g.GitHubTokenProtected = Json.S(o, "githubToken");
                g.FirstRun = Json.B(o, "firstRun", false);
            }
            catch { }
            return g;
        }

        // ---------- GitHub 토큰은 Windows DPAPI로 암호화해서 저장 ----------
        public string GitHubToken
        {
            get
            {
                if (string.IsNullOrEmpty(GitHubTokenProtected)) return "";
                try
                {
                    var bytes = System.Security.Cryptography.ProtectedData.Unprotect(
                        Convert.FromBase64String(GitHubTokenProtected), null,
                        System.Security.Cryptography.DataProtectionScope.CurrentUser);
                    return Encoding.UTF8.GetString(bytes);
                }
                catch { return ""; }
            }
            set
            {
                if (string.IsNullOrEmpty(value)) { GitHubTokenProtected = ""; }
                else
                {
                    var bytes = System.Security.Cryptography.ProtectedData.Protect(
                        Encoding.UTF8.GetBytes(value), null,
                        System.Security.Cryptography.DataProtectionScope.CurrentUser);
                    GitHubTokenProtected = Convert.ToBase64String(bytes);
                }
                Changed0();
            }
        }
    }
}
