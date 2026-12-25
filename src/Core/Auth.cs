using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    public class AuthException : Exception
    {
        public string Code;
        public AuthException(string message, string code = null) : base(message) { Code = code; }
    }

    public class DeviceCodeInfo
    {
        public string DeviceCode, UserCode, VerificationUri, Message;
        public int ExpiresIn, Interval;
    }

    public class MsaTokens
    {
        public string AccessToken, RefreshToken;
        public int ExpiresIn;
    }

    public class McAccount
    {
        public string Name, Uuid, AccessToken, UserType, Xuid;
        public DateTime ExpiresUtc;
        public bool IsMicrosoft { get { return UserType == "msa"; } }
    }

    public class XboxAuth
    {
        public string Token, Uhs, Xuid;
    }

    public class McTokenResult
    {
        public string AccessToken;
        public int ExpiresIn;
    }

    public class MsProfile
    {
        public string Id, Name;
    }

    /// <summary>Вход через Microsoft (device code flow) + Xbox Live + Minecraft Services.</summary>
    public static class MsAuth
    {
        private const string DeviceCodeUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode";
        private const string TokenUrl = "https://login.microsoftonline.com/consumers/oauth2/v2.0/token";
        private const string Scope = "XboxLive.SignIn XboxLive.offline_access";

        public static async Task<DeviceCodeInfo> RequestDeviceCodeAsync(Settings s, CancellationToken ct)
        {
            Dictionary<string, string> form = new Dictionary<string, string>();
            form["client_id"] = s.EffectiveClientId;
            form["scope"] = Scope;
            HttpResult r = await Http.PostFormAsync(DeviceCodeUrl, form, ct).ConfigureAwait(false);
            Dictionary<string, object> d = Json.ParseObject(r.Body);
            if (d == null) throw new AuthException("Сервер Microsoft вернул некорректный ответ (HTTP " + r.Status + ").");
            string err = Json.GetStr(d, "error");
            if (!r.Ok || !string.IsNullOrEmpty(err))
            {
                throw new AuthException("Не удалось начать вход через Microsoft: " + (Json.GetStr(d, "error_description") ?? err ?? ("HTTP " + r.Status)), err);
            }
            DeviceCodeInfo info = new DeviceCodeInfo();
            info.DeviceCode = Json.GetStr(d, "device_code");
            info.UserCode = Json.GetStr(d, "user_code");
            info.VerificationUri = Json.GetStr(d, "verification_uri", "https://www.microsoft.com/link");
            info.Message = Json.GetStr(d, "message", "");
            info.ExpiresIn = Json.GetInt(d, "expires_in", 900);
            info.Interval = Json.GetInt(d, "interval", 5);
            if (info.Interval <= 0) info.Interval = 5;
            if (string.IsNullOrEmpty(info.DeviceCode) || string.IsNullOrEmpty(info.UserCode))
                throw new AuthException("Сервер Microsoft не выдал код устройства.");
            return info;
        }

        private static MsaTokens ParseTokens(Dictionary<string, object> d)
        {
            if (d == null) return null;
            string at = Json.GetStr(d, "access_token");
            if (string.IsNullOrEmpty(at)) return null;
            return new MsaTokens { AccessToken = at, RefreshToken = Json.GetStr(d, "refresh_token", ""), ExpiresIn = Json.GetInt(d, "expires_in", 3600) };
        }

        private static string DescribeOAuthError(string error, string description)
        {
            switch (error)
            {
                case "expired_token": return "Время ожидания входа истекло. Попробуйте ещё раз.";
                case "authorization_declined": return "Вход был отменён в браузере.";
                case "bad_verification_code": return "Неверный код устройства.";
                case "invalid_grant": return "Сессия входа Microsoft истекла — войдите в аккаунт заново.";
                case "authorization_pending": return "Ожидание подтверждения входа…";
                default:
                    return "Ошибка входа Microsoft" + (string.IsNullOrEmpty(error) ? "" : " (" + error + ")") +
                           (string.IsNullOrEmpty(description) ? "" : ": " + description);
            }
        }

        /// <summary>Ждёт, пока пользователь подтвердит вход в браузере, и возвращает токены MSA.</summary>
        public static async Task<MsaTokens> WaitForDeviceTokenAsync(Settings s, DeviceCodeInfo info, CancellationToken ct)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(info.ExpiresIn > 0 ? info.ExpiresIn : 900);
            int interval = info.Interval > 0 ? info.Interval : 5;
            while (true)
            {
                await Task.Delay(interval * 1000, ct).ConfigureAwait(false);
                if (DateTime.UtcNow >= deadline) throw new AuthException("Время ожидания входа истекло. Попробуйте ещё раз.", "expired");
                Dictionary<string, string> form = new Dictionary<string, string>();
                form["client_id"] = s.EffectiveClientId;
                form["grant_type"] = "urn:ietf:params:oauth:grant-type:device_code";
                form["device_code"] = info.DeviceCode;
                HttpResult r;
                try { r = await Http.PostFormAsync(TokenUrl, form, ct).ConfigureAwait(false); }
                catch (OperationCanceledException) { throw; }
                catch { continue; } // временные проблемы сети — пробуем снова
                Dictionary<string, object> d = Json.ParseObject(r.Body);
                if (d == null) continue;
                string err = Json.GetStr(d, "error");
                if (err == "authorization_pending") continue;
                if (err == "slow_down") { interval += 5; continue; }
                if (!string.IsNullOrEmpty(err)) throw new AuthException(DescribeOAuthError(err, Json.GetStr(d, "error_description")), err);
                MsaTokens tok = ParseTokens(d);
                if (tok == null) throw new AuthException("Не удалось получить токен Microsoft.");
                return tok;
            }
        }

        public static async Task<MsaTokens> RefreshAsync(Settings s, string refreshToken, CancellationToken ct)
        {
            if (string.IsNullOrEmpty(refreshToken)) throw new AuthException("Нет токена обновления — войдите в аккаунт Microsoft заново.", "no_refresh");
            Dictionary<string, string> form = new Dictionary<string, string>();
            form["client_id"] = s.EffectiveClientId;
            form["grant_type"] = "refresh_token";
            form["refresh_token"] = refreshToken;
            form["scope"] = Scope;
            HttpResult r = await Http.PostFormAsync(TokenUrl, form, ct).ConfigureAwait(false);
            Dictionary<string, object> d = Json.ParseObject(r.Body);
            if (d == null) throw new AuthException("Сервер Microsoft вернул некорректный ответ (HTTP " + r.Status + ").");
            string err = Json.GetStr(d, "error");
            if (!string.IsNullOrEmpty(err) || !r.Ok)
            {
                string code = err ?? ("http_" + r.Status);
                throw new AuthException(DescribeOAuthError(err, Json.GetStr(d, "error_description")), code);
            }
            MsaTokens tok = ParseTokens(d);
            if (tok == null) throw new AuthException("Не удалось обновить токен Microsoft.");
            if (string.IsNullOrEmpty(tok.RefreshToken)) tok.RefreshToken = refreshToken;
            return tok;
        }

        public static async Task<XboxAuth> XboxUserAsync(string msaAccessToken, CancellationToken ct)
        {
            Dictionary<string, object> props = new Dictionary<string, object>();
            props["AuthMethod"] = "RPS";
            props["SiteName"] = "user.auth.xboxlive.com";
            props["RpsTicket"] = "d=" + msaAccessToken;
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["Properties"] = props;
            body["RelyingParty"] = "http://auth.xboxlive.com";
            body["TokenType"] = "JWT";
            Dictionary<string, string> headers = new Dictionary<string, string>();
            headers["x-xbl-contract-version"] = "1";
            HttpResult r = await Http.PostJsonAsync("https://user.auth.xboxlive.com/user/authenticate", Json.Serialize(body), headers, ct).ConfigureAwait(false);
            Dictionary<string, object> d = Json.ParseObject(r.Body);
            if (!r.Ok || d == null || string.IsNullOrEmpty(Json.GetStr(d, "Token")))
                throw new AuthException("Не удалось войти в Xbox Live (HTTP " + r.Status + "). " + ExtractApiError(r.Body), "xbl");
            XboxAuth x = new XboxAuth();
            x.Token = Json.GetStr(d, "Token");
            x.Uhs = ExtractClaim(d, "uhs");
            if (string.IsNullOrEmpty(x.Uhs)) throw new AuthException("Xbox Live не вернул идентификатор пользователя.", "xbl");
            return x;
        }

        public static async Task<XboxAuth> XstsAsync(string xblToken, CancellationToken ct)
        {
            Dictionary<string, object> props = new Dictionary<string, object>();
            props["SandboxId"] = "RETAIL";
            props["UserTokens"] = new object[] { xblToken };
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["Properties"] = props;
            body["RelyingParty"] = "rp://api.minecraftservices.com/";
            body["TokenType"] = "JWT";
            Dictionary<string, string> headers = new Dictionary<string, string>();
            headers["x-xbl-contract-version"] = "1";
            HttpResult r = await Http.PostJsonAsync("https://xsts.auth.xboxlive.com/xsts/authorize", Json.Serialize(body), headers, ct).ConfigureAwait(false);
            Dictionary<string, object> d = Json.ParseObject(r.Body);
            if (!r.Ok || d == null || string.IsNullOrEmpty(Json.GetStr(d, "Token")))
            {
                long xerr = d != null ? Json.GetLong(d, "XErr", 0) : 0;
                string msg;
                switch (xerr)
                {
                    case 2148916233: msg = "У этого аккаунта Microsoft нет профиля Xbox Live. Зайдите на minecraft.net и создайте профиль, затем повторите вход."; break;
                    case 2148916235: msg = "Xbox Live недоступен в вашей стране или регионе."; break;
                    case 2148916238: msg = "Аккаунт несовершеннолетний и не добавлен в семейную группу Microsoft. Попросите взрослого добавить аккаунт в семью."; break;
                    case 2148916236:
                    case 2148916237: msg = "Аккаунту требуется подтверждение возраста. Войдите на login.live.com и подтвердите возраст."; break;
                    default:
                        msg = xerr != 0 ? "Ошибка авторизации Xbox Live (код " + xerr + ")." : "Не удалось авторизоваться в Xbox Live (HTTP " + r.Status + "). " + ExtractApiError(r.Body);
                        break;
                }
                throw new AuthException(msg, "xsts");
            }
            XboxAuth x = new XboxAuth();
            x.Token = Json.GetStr(d, "Token");
            x.Uhs = ExtractClaim(d, "uhs");
            x.Xuid = ExtractClaim(d, "xid");
            return x;
        }

        private static string ExtractClaim(Dictionary<string, object> d, string name)
        {
            Dictionary<string, object> dc = Json.GetObj(d, "DisplayClaims");
            object[] xui = dc != null ? Json.GetArr(dc, "xui") : null;
            if (xui == null || xui.Length == 0) return "";
            Dictionary<string, object> first = xui[0] as Dictionary<string, object>;
            return Json.GetStr(first, name, "");
        }

        public static async Task<McTokenResult> MinecraftLoginAsync(string uhs, string xsts, CancellationToken ct)
        {
            string xtoken = "XBL3.0 x=" + uhs + ";" + xsts;
            Dictionary<string, object> body = new Dictionary<string, object>();
            body["xtoken"] = xtoken;
            body["platform"] = "PC_LAUNCHER";
            HttpResult r = await Http.PostJsonAsync("https://api.minecraftservices.com/launcher/login", Json.Serialize(body), null, ct).ConfigureAwait(false);
            if (!r.Ok)
            {
                Dictionary<string, object> body2 = new Dictionary<string, object>();
                body2["identityToken"] = xtoken;
                r = await Http.PostJsonAsync("https://api.minecraftservices.com/authentication/login_with_xbox", Json.Serialize(body2), null, ct).ConfigureAwait(false);
            }
            if (!r.Ok) throw new AuthException("Не удалось войти в Minecraft (HTTP " + r.Status + "). " + ExtractApiError(r.Body), "mc_login");
            Dictionary<string, object> d = Json.ParseObject(r.Body);
            string token = d != null ? Json.GetStr(d, "access_token") : null;
            if (string.IsNullOrEmpty(token)) throw new AuthException("Minecraft не выдал токен доступа.", "mc_login");
            McTokenResult res = new McTokenResult();
            res.AccessToken = token;
            res.ExpiresIn = Json.GetInt(d, "expires_in", 86400);
            return res;
        }

        public static async Task<MsProfile> GetProfileAsync(string mcToken, CancellationToken ct)
        {
            Dictionary<string, string> headers = new Dictionary<string, string>();
            headers["Authorization"] = "Bearer " + mcToken;
            HttpResult r = await Http.SendAsync(HttpMethod.Get, "https://api.minecraftservices.com/minecraft/profile", null, null, headers, ct, 45).ConfigureAwait(false);
            if (r.Status == 404) throw new AuthException("На этом аккаунте Microsoft не куплена Minecraft: Java Edition (профиль не найден).", "not_owned");
            if (!r.Ok) throw new AuthException("Не удалось получить профиль Minecraft (HTTP " + r.Status + "). " + ExtractApiError(r.Body), "profile");
            Dictionary<string, object> d = Json.ParseObject(r.Body);
            string id = d != null ? Json.GetStr(d, "id") : null;
            string name = d != null ? Json.GetStr(d, "name") : null;
            if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name)) throw new AuthException("Некорректный ответ профиля Minecraft.", "profile");
            MsProfile p = new MsProfile();
            p.Id = id.Replace("-", "");
            p.Name = name;
            return p;
        }

        private static string ExtractApiError(string body)
        {
            try
            {
                Dictionary<string, object> d = Json.ParseObject(body);
                if (d == null) return "";
                string msg = Json.GetStr(d, "errorMessage") ?? Json.GetStr(d, "message") ?? Json.GetStr(d, "error") ?? "";
                return msg;
            }
            catch { return ""; }
        }

        /// <summary>Полная цепочка после получения токенов Microsoft: Xbox → XSTS → Minecraft → профиль. Сохраняет всё в настройки.</summary>
        public static async Task<McAccount> CompleteLoginAsync(Settings s, MsaTokens msa, Action<string> status, CancellationToken ct)
        {
            if (status != null) status("Вход в Xbox Live…");
            XboxAuth xbl = await XboxUserAsync(msa.AccessToken, ct).ConfigureAwait(false);
            if (status != null) status("Авторизация Xbox Live…");
            XboxAuth xsts = await XstsAsync(xbl.Token, ct).ConfigureAwait(false);
            if (status != null) status("Вход в Minecraft…");
            McTokenResult mc = await MinecraftLoginAsync(xsts.Uhs, xsts.Token, ct).ConfigureAwait(false);
            if (status != null) status("Загрузка профиля…");
            MsProfile profile = await GetProfileAsync(mc.AccessToken, ct).ConfigureAwait(false);
            s.RefreshToken = msa.RefreshToken;
            s.McToken = mc.AccessToken;
            s.McTokenExpires = DateTime.UtcNow.AddSeconds(mc.ExpiresIn).ToString("o", CultureInfo.InvariantCulture);
            s.MsName = profile.Name;
            s.MsUuid = profile.Id;
            s.MsXuid = xsts.Xuid ?? "";
            s.AccountType = "microsoft";
            s.Save();
            return BuildMicrosoftAccount(s);
        }

        public static async Task<McAccount> RefreshMicrosoftAsync(Settings s, CancellationToken ct)
        {
            string rt = s.RefreshToken;
            if (string.IsNullOrEmpty(rt)) throw new AuthException("Вы не вошли в аккаунт Microsoft. Откройте окно аккаунтов и войдите заново.", "no_refresh");
            MsaTokens msa = await RefreshAsync(s, rt, ct).ConfigureAwait(false);
            return await CompleteLoginAsync(s, msa, null, ct).ConfigureAwait(false);
        }

        public static McAccount OfflineAccount(string nick)
        {
            return new McAccount { Name = nick, Uuid = Util.OfflineUuid(nick), AccessToken = "0", UserType = "legacy", Xuid = "0", ExpiresUtc = DateTime.MaxValue };
        }

        public static McAccount BuildMicrosoftAccount(Settings s)
        {
            if (!s.HasMicrosoftAccount || string.IsNullOrEmpty(s.McToken)) throw new AuthException("Аккаунт Microsoft не подключён.", "not_logged");
            DateTime exp = DateTime.MinValue;
            DateTime.TryParse(s.McTokenExpires, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out exp);
            return new McAccount { Name = s.MsName, Uuid = s.MsUuid, AccessToken = s.McToken, UserType = "msa", Xuid = s.MsXuid ?? "0", ExpiresUtc = exp == DateTime.MinValue ? DateTime.UtcNow.AddHours(1) : exp.ToUniversalTime() };
        }

        /// <summary>Возвращает аккаунт для запуска: офлайн из ника или Microsoft (при необходимости обновляет токен).</summary>
        public static async Task<McAccount> EnsureAccountAsync(Settings s, CancellationToken ct)
        {
            if (s.AccountType == "microsoft")
            {
                if (s.HasMicrosoftAccount && !string.IsNullOrEmpty(s.McToken))
                {
                    McAccount cached = BuildMicrosoftAccount(s);
                    if (cached.ExpiresUtc > DateTime.UtcNow.AddMinutes(3)) return cached;
                }
                return await RefreshMicrosoftAsync(s, ct).ConfigureAwait(false);
            }
            if (!Util.IsValidNickname(s.Nickname)) throw new Exception("Некорректный никнейм. Используйте 3–16 символов: латинские буквы, цифры и «_».");
            return OfflineAccount(s.Nickname);
        }
    }
}
