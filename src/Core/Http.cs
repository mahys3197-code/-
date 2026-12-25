using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace ZebroY.Core
{
    public class HttpResult
    {
        public int Status;
        public string Body;
        public bool Ok { get { return Status >= 200 && Status < 300; } }
    }

    /// <summary>HTTP-клиент с повторами, таймаутами и потоковой загрузкой файлов.</summary>
    public static class Http
    {
        private static readonly HttpClient Client;

        static Http()
        {
            try
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072 | (SecurityProtocolType)768 | SecurityProtocolType.Tls;
                ServicePointManager.DefaultConnectionLimit = 32;
                ServicePointManager.Expect100Continue = false;
                ServicePointManager.CheckCertificateRevocationList = false;
            }
            catch { }
            HttpClientHandler h = new HttpClientHandler();
            h.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            h.UseCookies = false;
            h.AllowAutoRedirect = true;
            Client = new HttpClient(h);
            Client.Timeout = Timeout.InfiniteTimeSpan;
            Client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "ZebroYLauncher/1.0");
        }

        private static string ShortUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return "";
            try
            {
                Uri u = new Uri(url);
                return u.Host + u.AbsolutePath;
            }
            catch { return url; }
        }

        public static async Task<HttpResult> SendAsync(HttpMethod method, string url, string body, string contentType,
            Dictionary<string, string> headers, CancellationToken ct, int timeoutSec)
        {
            using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
                using (HttpRequestMessage req = new HttpRequestMessage(method, url))
                {
                    if (body != null)
                    {
                        req.Content = new StringContent(body, Encoding.UTF8, contentType ?? "application/json");
                    }
                    if (headers != null)
                    {
                        foreach (KeyValuePair<string, string> kv in headers) req.Headers.TryAddWithoutValidation(kv.Key, kv.Value);
                    }
                    try
                    {
                        using (HttpResponseMessage resp = await Client.SendAsync(req, HttpCompletionOption.ResponseContentRead, cts.Token).ConfigureAwait(false))
                        {
                            string text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
                            return new HttpResult { Status = (int)resp.StatusCode, Body = text };
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        if (ct.IsCancellationRequested) throw;
                        throw new Exception("Превышено время ожидания ответа сервера (" + ShortUrl(url) + ").");
                    }
                }
            }
        }

        public static async Task<string> GetStringAsync(string url, CancellationToken ct, int retries = 3)
        {
            Exception last = null;
            for (int attempt = 1; attempt <= retries; attempt++)
            {
                try
                {
                    HttpResult r = await SendAsync(HttpMethod.Get, url, null, null, null, ct, 45).ConfigureAwait(false);
                    if (r.Ok) return r.Body;
                    last = new Exception("HTTP " + r.Status);
                    if (r.Status >= 400 && r.Status < 500 && r.Status != 429) break;
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { last = ex; }
                if (attempt < retries) await Task.Delay(500 * attempt, ct).ConfigureAwait(false);
            }
            throw new Exception("Не удалось загрузить " + ShortUrl(url) + ": " + (last != null ? last.Message : "ошибка сети"), last);
        }

        /// <summary>Скачивает небольшие двоичные данные (например, иконки и скины) в память.</summary>
        public static async Task<byte[]> GetBytesAsync(string url, CancellationToken ct, int timeoutSec = 30)
        {
            using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
                try
                {
                    using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                    using (HttpResponseMessage resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false))
                    {
                        if (!resp.IsSuccessStatusCode) throw new Exception("HTTP " + (int)resp.StatusCode);
                        using (Stream s = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (MemoryStream ms = new MemoryStream())
                        {
                            byte[] buf = new byte[16384];
                            while (true)
                            {
                                cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
                                int n = await s.ReadAsync(buf, 0, buf.Length, cts.Token).ConfigureAwait(false);
                                if (n <= 0) break;
                                ms.Write(buf, 0, n);
                                if (ms.Length > 16 * 1024 * 1024) throw new Exception("файл слишком большой");
                            }
                            return ms.ToArray();
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    if (ct.IsCancellationRequested) throw;
                    throw new Exception("Превышено время ожидания загрузки (" + ShortUrl(url) + ").");
                }
            }
        }

        public static async Task<Dictionary<string, object>> GetJsonAsync(string url, CancellationToken ct)
        {
            string text = await GetStringAsync(url, ct).ConfigureAwait(false);
            Dictionary<string, object> obj = Json.ParseObject(text);
            if (obj == null) throw new Exception("Сервер вернул некорректный JSON (" + ShortUrl(url) + ").");
            return obj;
        }

        public static async Task<HttpResult> PostJsonAsync(string url, string json, Dictionary<string, string> headers, CancellationToken ct)
        {
            Dictionary<string, string> h = new Dictionary<string, string>();
            h["Accept"] = "application/json";
            if (headers != null) foreach (KeyValuePair<string, string> kv in headers) h[kv.Key] = kv.Value;
            return await SendAsync(HttpMethod.Post, url, json, "application/json", h, ct, 45).ConfigureAwait(false);
        }

        public static async Task<HttpResult> PostFormAsync(string url, Dictionary<string, string> form, CancellationToken ct)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> kv in form)
            {
                if (sb.Length > 0) sb.Append('&');
                sb.Append(Uri.EscapeDataString(kv.Key)).Append('=').Append(Uri.EscapeDataString(kv.Value ?? ""));
            }
            Dictionary<string, string> h = new Dictionary<string, string>();
            h["Accept"] = "application/json";
            return await SendAsync(HttpMethod.Post, url, sb.ToString(), "application/x-www-form-urlencoded", h, ct, 45).ConfigureAwait(false);
        }

        /// <summary>Скачивает файл во временный .part, проверяет размер и SHA-1 и атомарно перемещает на место.</summary>
        public static async Task DownloadAsync(string url, string dest, string sha1, long size, CancellationToken ct,
            Action<long, long> progress = null, int retries = 3)
        {
            if (string.IsNullOrEmpty(url)) throw new Exception("Пустой URL загрузки для " + dest);
            Util.EnsureDir(Path.GetDirectoryName(dest));
            string part = dest + ".part";
            Exception last = null;
            const int IdleTimeoutSec = 30;
            for (int attempt = 1; attempt <= retries; attempt++)
            {
                bool timedOut = false;
                try
                {
                    // Токен с таймаутом простоя: если сервер перестал присылать данные,
                    // соединение принудительно закрывается (в .NET Framework отмена сама по себе не прерывает ReadAsync).
                    using (CancellationTokenSource cts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                    {
                        cts.CancelAfter(TimeSpan.FromSeconds(IdleTimeoutSec));
                        HttpResponseMessage resp = null;
                        Stream input = null;
                        try
                        {
                            using (HttpRequestMessage req = new HttpRequestMessage(HttpMethod.Get, url))
                            using (cts.Token.Register(delegate
                            {
                                try { Stream s = input; if (s != null) s.Dispose(); } catch { }
                                try { HttpResponseMessage r = resp; if (r != null) r.Dispose(); } catch { }
                            }))
                            {
                                resp = await Client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, cts.Token).ConfigureAwait(false);
                                if (!resp.IsSuccessStatusCode) throw new Exception("HTTP " + (int)resp.StatusCode);
                                long total = size > 0 ? size : (resp.Content.Headers.ContentLength ?? 0);
                                Util.TryDelete(part);
                                cts.CancelAfter(TimeSpan.FromSeconds(IdleTimeoutSec));
                                input = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
                                long done = 0;
                                using (FileStream fs = new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None, 65536, true))
                                {
                                    byte[] buf = new byte[65536];
                                    long lastReport = 0;
                                    while (true)
                                    {
                                        cts.CancelAfter(TimeSpan.FromSeconds(IdleTimeoutSec));
                                        int n = await input.ReadAsync(buf, 0, buf.Length, cts.Token).ConfigureAwait(false);
                                        if (n <= 0) break;
                                        cts.CancelAfter(TimeSpan.FromSeconds(IdleTimeoutSec));
                                        await fs.WriteAsync(buf, 0, n, cts.Token).ConfigureAwait(false);
                                        done += n;
                                        if (progress != null && (done - lastReport >= 65536 || done == total))
                                        {
                                            progress(done, total);
                                            lastReport = done;
                                        }
                                    }
                                }
                                long actual = new FileInfo(part).Length;
                                if (size > 0 && actual != size) throw new Exception("размер файла не совпадает (" + actual + " вместо " + size + ")");
                                if (!string.IsNullOrEmpty(sha1))
                                {
                                    string h = Util.Sha1File(part);
                                    if (!string.Equals(h, sha1, StringComparison.OrdinalIgnoreCase)) throw new Exception("контрольная сумма SHA-1 не совпадает");
                                }
                                if (progress != null) progress(actual, total > 0 ? total : actual);
                                Util.SafeMove(part, dest, true);
                                return;
                            }
                        }
                        catch (Exception)
                        {
                            if (cts.IsCancellationRequested && !ct.IsCancellationRequested)
                            {
                                timedOut = true;
                                throw new Exception("сервер перестал отвечать (таймаут " + IdleTimeoutSec + " с)");
                            }
                            throw;
                        }
                        finally
                        {
                            try { if (input != null) input.Dispose(); } catch { }
                            try { if (resp != null) resp.Dispose(); } catch { }
                        }
                    }
                }
                catch (OperationCanceledException)
                {
                    Util.TryDelete(part);
                    if (ct.IsCancellationRequested) throw;
                    last = new Exception(timedOut ? "сервер перестал отвечать" : "превышено время ожидания загрузки");
                }
                catch (Exception ex)
                {
                    Util.TryDelete(part);
                    if (ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    last = ex;
                }
                if (attempt < retries) await Task.Delay(700 * attempt, ct).ConfigureAwait(false);
            }
            throw new Exception("Не удалось скачать " + ShortUrl(url) + ": " + (last != null ? last.Message : "ошибка"), last);
        }
    }
}
