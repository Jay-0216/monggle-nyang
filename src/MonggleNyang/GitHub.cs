using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;

namespace MonggleNyang
{
    /// <summary>
    /// 서버 없이 GitHub 저장소를 "펫 목록"으로 써요.
    /// - 구경: 저장소의 pets 폴더에 있는 json 파일들을 읽어요 (로그인 필요 없음).
    /// - 공유: 내 GitHub 계정으로 저장소를 포크하고, 내 펫 파일을 올린 뒤 풀 리퀘스트를 만들어요.
    ///   저장소 주인은 바로 pets 폴더에 올라가요.
    /// </summary>
    public static class GitHub
    {
        /// <summary>펫 목록 저장소.</summary>
        public const string Owner = "Jay-0216";
        public const string Repo = "monggle-nyang";

        /// <summary>
        /// GitHub OAuth App의 Client ID. 넣어 두면 "GitHub로 로그인" 버튼이 코드 입력 방식(디바이스 플로)으로 동작해요.
        /// 비어 있으면 토큰을 붙여 넣는 방식으로 로그인해요. 만드는 법은 README의 "공유 로그인 설정"을 보세요.
        /// </summary>
        public const string ClientId = "";

        public static bool HasOAuth { get { return !string.IsNullOrEmpty(ClientId); } }

        public static string RepoUrl { get { return "https://github.com/" + Owner + "/" + Repo; } }

        static HttpClient http;

        static HttpClient Http
        {
            get
            {
                if (http != null) return http;
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("MonggleNyang/1.0");
                return http;
            }
        }

        static async Task<object> Call(HttpMethod method, string url, string token, object body = null, bool allowFail = false)
        {
            var req = new HttpRequestMessage(method, url.StartsWith("http") ? url : "https://api.github.com" + url);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            req.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
            if (!string.IsNullOrEmpty(token)) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body != null) req.Content = new StringContent(Json.Write(body), Encoding.UTF8, "application/json");
            using (var res = await Http.SendAsync(req).ConfigureAwait(false))
            {
                string text = await res.Content.ReadAsStringAsync().ConfigureAwait(false);
                if (!res.IsSuccessStatusCode)
                {
                    if (allowFail) return null;
                    string msg = "";
                    try { msg = Json.S(Json.Parse(text), "message"); } catch { }
                    throw new Exception(Friendly((int)res.StatusCode, msg));
                }
                if (string.IsNullOrWhiteSpace(text)) return null;
                return Json.Parse(text);
            }
        }

        static string Friendly(int code, string msg)
        {
            if (code == 401) return "로그인이 만료됐어요. 다시 로그인해 주세요.";
            if (code == 403 && msg.IndexOf("rate limit", StringComparison.OrdinalIgnoreCase) >= 0) return "GitHub 요청이 너무 많았어요. 잠시 뒤에 다시 해 주세요.";
            if (code == 404) return "펫 목록을 찾지 못했어요. (" + msg + ")";
            return "GitHub 오류 " + code + (string.IsNullOrEmpty(msg) ? "" : ": " + msg);
        }

        // ---------------- 구경 ----------------
        public static async Task<List<FriendPet>> ListPets(string token)
        {
            var result = new List<FriendPet>();
            var files = await Call(HttpMethod.Get, "/repos/" + Owner + "/" + Repo + "/contents/pets", token, null, true).ConfigureAwait(false) as List<object>;
            if (files == null) return result;
            var tasks = new List<Task<FriendPet>>();
            foreach (var f in files)
            {
                string name = Json.S(f, "name");
                string url = Json.S(f, "download_url");
                if (!name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || string.IsNullOrEmpty(url)) continue;
                if (tasks.Count >= 120) break;
                tasks.Add(FetchPet(url, name.Substring(0, name.Length - 5)));
            }
            var pets = await Task.WhenAll(tasks).ConfigureAwait(false);
            foreach (var p in pets) if (p != null) result.Add(p);
            result.Sort((a, b) => string.CompareOrdinal(b.Created, a.Created));
            return result;
        }

        static async Task<FriendPet> FetchPet(string url, string id)
        {
            try
            {
                string text = await Http.GetStringAsync(url).ConfigureAwait(false);
                var p = FriendPet.FromJson(Json.Parse(text), id);
                p.Id = id;
                return p;
            }
            catch { return null; }
        }

        // ---------------- 로그인 (디바이스 플로) ----------------
        public sealed class DeviceCode
        {
            public string Device, User, Uri;
            public int Interval;
        }

        public static async Task<DeviceCode> StartDeviceLogin()
        {
            var form = new FormUrlEncodedContent(new Dictionary<string, string> { { "client_id", ClientId }, { "scope", "public_repo" } });
            var req = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/device/code") { Content = form };
            req.Headers.Accept.ParseAdd("application/json");
            using (var res = await Http.SendAsync(req).ConfigureAwait(false))
            {
                var o = Json.Parse(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
                if (!res.IsSuccessStatusCode || Json.S(o, "device_code") == "") throw new Exception("로그인 코드를 받지 못했어요. " + Json.S(o, "error_description"));
                return new DeviceCode
                {
                    Device = Json.S(o, "device_code"),
                    User = Json.S(o, "user_code"),
                    Uri = Json.S(o, "verification_uri", "https://github.com/login/device"),
                    Interval = (int)Json.N(o, "interval", 5),
                };
            }
        }

        /// <summary>사용자가 코드를 입력할 때까지 기다렸다가 토큰을 돌려줘요.</summary>
        public static async Task<string> WaitDeviceLogin(DeviceCode dc, Func<bool> cancelled)
        {
            int interval = Math.Max(5, dc.Interval);
            var until = DateTime.UtcNow.AddMinutes(15);
            while (DateTime.UtcNow < until && !cancelled())
            {
                await Task.Delay(interval * 1000).ConfigureAwait(false);
                var form = new FormUrlEncodedContent(new Dictionary<string, string>
                {
                    { "client_id", ClientId }, { "device_code", dc.Device },
                    { "grant_type", "urn:ietf:params:oauth:grant-type:device_code" },
                });
                var req = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/oauth/access_token") { Content = form };
                req.Headers.Accept.ParseAdd("application/json");
                using (var res = await Http.SendAsync(req).ConfigureAwait(false))
                {
                    var o = Json.Parse(await res.Content.ReadAsStringAsync().ConfigureAwait(false));
                    string token = Json.S(o, "access_token");
                    if (token != "") return token;
                    string err = Json.S(o, "error");
                    if (err == "slow_down") interval += 5;
                    else if (err != "authorization_pending") throw new Exception("로그인이 취소됐어요. (" + err + ")");
                }
            }
            return null;
        }

        public static async Task<string> GetLogin(string token)
        {
            var me = await Call(HttpMethod.Get, "/user", token).ConfigureAwait(false);
            return Json.S(me, "login");
        }

        // ---------------- 공유 ----------------
        /// <summary>내 펫을 펫 목록에 올려요. 올라간 곳(풀 리퀘스트나 파일)의 주소를 돌려줘요.</summary>
        public static async Task<string> SharePet(string token, FriendPet pet, Action<string> progress)
        {
            progress("GitHub 계정 확인 중...");
            string login = await GetLogin(token).ConfigureAwait(false);
            pet.Owner = login;
            string stamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            pet.Id = login + "-" + stamp;
            pet.Created = DateTime.Now.ToString("yyyy-MM-dd");
            string path = "pets/" + pet.Id + ".json";
            string content = Convert.ToBase64String(Encoding.UTF8.GetBytes(Json.Write(pet.ToJson(), true) + "\n"));
            string message = "새 펫: " + pet.Name + " (by " + login + ")";

            var repo = await Call(HttpMethod.Get, "/repos/" + Owner + "/" + Repo, token).ConfigureAwait(false);
            string baseBranch = Json.S(repo, "default_branch", "main");

            if (string.Equals(login, Owner, StringComparison.OrdinalIgnoreCase))
            {
                progress("펫 목록에 올리는 중...");
                var put = await Call(HttpMethod.Put, "/repos/" + Owner + "/" + Repo + "/contents/" + path, token,
                    new Dictionary<string, object> { { "message", message }, { "content", content }, { "branch", baseBranch } }).ConfigureAwait(false);
                return Json.S(Json.O(put, "content"), "html_url", RepoUrl);
            }

            progress("내 계정으로 펫 목록 복사 중...");
            var fork = await Call(HttpMethod.Post, "/repos/" + Owner + "/" + Repo + "/forks", token, new Dictionary<string, object>()).ConfigureAwait(false);
            string forkName = Json.S(fork, "full_name", login + "/" + Repo);

            // 포크가 준비될 때까지 기다려요
            string sha = null;
            for (int i = 0; i < 30 && sha == null; i++)
            {
                var r = await Call(HttpMethod.Get, "/repos/" + forkName + "/git/ref/heads/" + baseBranch, token, null, true).ConfigureAwait(false);
                sha = Json.S(Json.O(r, "object"), "sha", null);
                if (sha == null) await Task.Delay(2000).ConfigureAwait(false);
            }
            if (sha == null) throw new Exception("복사본이 아직 준비되지 않았어요. 잠시 뒤에 다시 눌러 주세요.");
            await Call(HttpMethod.Post, "/repos/" + forkName + "/merge-upstream", token,
                new Dictionary<string, object> { { "branch", baseBranch } }, true).ConfigureAwait(false);
            var r2 = await Call(HttpMethod.Get, "/repos/" + forkName + "/git/ref/heads/" + baseBranch, token, null, true).ConfigureAwait(false);
            sha = Json.S(Json.O(r2, "object"), "sha", sha);

            progress("펫 파일 올리는 중...");
            string branch = "pet-" + stamp;
            await Call(HttpMethod.Post, "/repos/" + forkName + "/git/refs", token,
                new Dictionary<string, object> { { "ref", "refs/heads/" + branch }, { "sha", sha } }).ConfigureAwait(false);
            await Call(HttpMethod.Put, "/repos/" + forkName + "/contents/" + path, token,
                new Dictionary<string, object> { { "message", message }, { "content", content }, { "branch", branch } }).ConfigureAwait(false);

            progress("공유 요청 보내는 중...");
            string forkOwner = forkName.Split('/')[0];
            var pr = await Call(HttpMethod.Post, "/repos/" + Owner + "/" + Repo + "/pulls", token, new Dictionary<string, object>
            {
                { "title", "🐾 " + message },
                { "head", forkOwner + ":" + branch },
                { "base", baseBranch },
                { "body", "몽글냥 앱에서 보낸 펫 공유예요.\n\n- 이름: " + pet.Name + "\n- 품종: " + Catalog.GetBreed(pet.Look.Breed).Name + "\n- 한마디: " + pet.Message },
            }).ConfigureAwait(false);
            return Json.S(pr, "html_url", RepoUrl + "/pulls");
        }
    }
}
