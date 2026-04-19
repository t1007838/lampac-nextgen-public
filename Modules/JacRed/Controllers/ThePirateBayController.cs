using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JacRed.Controllers
{
    [AllowAnonymous]
    [Route("thepiratebay/[action]")]
    public class ThePirateBayController : JacBaseController
    {
        #region search
        public static Task<bool> search(string host, ConcurrentBag<TorrentDetails> torrents, string query, string[] cats)
        {
            if (!jackett.ThePirateBay.enable || jackett.ThePirateBay.showdown)
                return Task.FromResult(false);

            return Joinparse(torrents, () => parsePage(host, query, cats));
        }
        #endregion


        #region parseMagnet
        async public Task<ActionResult> parseMagnet(string url)
        {
            if (!jackett.ThePirateBay.enable || ModInit.conf.disableJackett)
                return Content("disable");

            var proxyManager = new ProxyManager("thepiratebay", jackett.ThePirateBay);

            string html = await Http.Get(url, proxy: proxyManager.Get(), timeoutSeconds: 10);
            if (html == null)
                return Content("error");

            string magnet = new Regex("href=\"(magnet:\\?xt=[^\"]+)\"").Match(html).Groups[1].Value;
            if (string.IsNullOrWhiteSpace(magnet))
                return Content("error");

            return Redirect(magnet);
        }
        #endregion

        #region parsePage
        async static ValueTask<List<TorrentDetails>> parsePage(string host, string query, string[] cats)
        {
            var proxyManager = new ProxyManager("thepiratebay", jackett.ThePirateBay);

            // Using apibay.org — the public API for The Pirate Bay
            string json = await Http.Get($"https://apibay.org/q.php?q={HttpUtility.UrlEncode(query)}", proxy: proxyManager.Get(), timeoutSeconds: jackett.timeoutSeconds);

            if (json == null || json.Contains("\"name\":\"No results\""))
            {
                if (json == null)
                {
                    consoleErrorLog("thepiratebay");
                    proxyManager.Refresh();
                }
                return null;
            }

            var torrents = new List<TorrentDetails>();

            try
            {
                var items = System.Text.Json.JsonSerializer.Deserialize<List<Dictionary<string, object>>>(json);
                if (items == null)
                    return null;

                foreach (var item in items)
                {
                    #region Данные раздачи
                    string name = item.ContainsKey("name") ? item["name"]?.ToString() : null;
                    string infoHash = item.ContainsKey("info_hash") ? item["info_hash"]?.ToString() : null;
                    string _sid = item.ContainsKey("seeders") ? item["seeders"]?.ToString() : null;
                    string _pir = item.ContainsKey("leechers") ? item["leechers"]?.ToString() : null;
                    string _size = item.ContainsKey("size") ? item["size"]?.ToString() : null;
                    string _cat = item.ContainsKey("category") ? item["category"]?.ToString() : null;
                    string _added = item.ContainsKey("added") ? item["added"]?.ToString() : null;

                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(infoHash) || infoHash == "0000000000000000000000000000000000000000")
                        continue;

                    string magnet = $"magnet:?xt=urn:btih:{infoHash}&dn={HttpUtility.UrlEncode(name)}";
                    #endregion

                    #region types
                    string[] types = null;

                    // TPB category codes: 2xx = Movies, 4xx = TV, 6xx = Other
                    if (int.TryParse(_cat, out int catNum))
                    {
                        if (catNum >= 200 && catNum < 300)
                            types = new string[] { "movie" };
                        else if (catNum >= 400 && catNum < 500)
                            types = new string[] { "serial" };
                    }

                    if (cats != null && types != null)
                    {
                        bool isok = false;
                        foreach (string c in cats)
                        {
                            if (types.Contains(c))
                                isok = true;
                        }

                        if (!isok)
                            continue;
                    }
                    #endregion

                    int.TryParse(_sid, out int sid);
                    int.TryParse(_pir, out int pir);

                    long.TryParse(_size, out long size);
                    string sizeName = size > 0 ? tParse.BytesToString(size) : null;

                    DateTime createTime = default;
                    if (long.TryParse(_added, out long unixTime) && unixTime > 0)
                        createTime = DateTimeOffset.FromUnixTimeSeconds(unixTime).DateTime;

                    torrents.Add(new TorrentDetails()
                    {
                        trackerName = "thepiratebay",
                        types = types,
                        url = $"{jackett.ThePirateBay.host}/description.php?id={item["id"]}",
                        title = name,
                        sid = sid,
                        pir = pir,
                        sizeName = sizeName,
                        size = size,
                        magnet = magnet,
                        createTime = createTime
                    });
                }
            }
            catch
            {
                consoleErrorLog("thepiratebay");
                return null;
            }

            return torrents;
        }
        #endregion
    }
}
