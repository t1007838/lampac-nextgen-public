using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JacRed.Controllers
{
    [AllowAnonymous]
    [Route("1337x/[action]")]
    public class X1337Controller : JacBaseController
    {
        #region search
        public static Task<bool> search(string host, ConcurrentBag<TorrentDetails> torrents, string query, string[] cats)
        {
            if (!jackett.X1337.enable || jackett.X1337.showdown)
                return Task.FromResult(false);

            return Joinparse(torrents, () => parsePage(host, query, cats));
        }
        #endregion


        #region parseMagnet
        async public Task<ActionResult> parseMagnet(string url)
        {
            if (!jackett.X1337.enable || ModInit.conf.disableJackett)
                return Content("disable");

            var proxyManager = new ProxyManager("1337x", jackett.X1337);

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
            var proxyManager = new ProxyManager("1337x", jackett.X1337);

            string html = await Http.Get($"{jackett.X1337.host}/search/{HttpUtility.UrlEncode(query)}/1/", proxy: proxyManager.Get(), timeoutSeconds: jackett.timeoutSeconds);

            if (html == null || !html.Contains("search-page"))
            {
                consoleErrorLog("1337x");
                proxyManager.Refresh();
                return null;
            }

            var torrents = new List<TorrentDetails>();

            foreach (string row in html.Split("<tr>").Skip(1))
            {
                if (string.IsNullOrWhiteSpace(row) || !row.Contains("</tr>"))
                    continue;

                #region Локальный метод - Match
                string Match(string pattern, int index = 1)
                {
                    string res = HttpUtility.HtmlDecode(new Regex(pattern, RegexOptions.IgnoreCase).Match(row).Groups[index].Value.Trim());
                    res = Regex.Replace(res, "[\n\r\t ]+", " ");
                    return res.Trim();
                }
                #endregion

                #region Данные раздачи
                string link = Match("href=\"(/torrent/[^\"]+)\"");
                string title = Match("class=\"cellMainLink\">([^<]+)</a>");

                if (string.IsNullOrWhiteSpace(title))
                    title = Match("href=\"/torrent/[^\"]+\">([^<]+)</a>");

                string _sid = Match("class=\"seeds\">([0-9]+)");
                string _pir = Match("class=\"leeches\">([0-9]+)");
                string sizeName = Match("class=\"size[^\"]*\">([0-9\\.]+ [A-Za-z]+)");
                string dateStr = Match("<td class=\"coll-date\">([^<]+)</td>");

                if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(link))
                    continue;

                string url = $"{jackett.X1337.host}{link}";
                #endregion

                #region types
                string[] types = null;
                string cat = Match("href=\"/sub/[^/]+/([^/\"]+)");

                if (cat.Contains("movie") || cat.Contains("Movie"))
                    types = new string[] { "movie" };
                else if (cat.Contains("TV"))
                    types = new string[] { "serial" };
                else if (cat.Contains("Anime"))
                    types = new string[] { "anime" };
                else if (cat.Contains("Documentar"))
                    types = new string[] { "documovie" };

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

                torrents.Add(new TorrentDetails()
                {
                    trackerName = "1337x",
                    types = types,
                    url = url,
                    title = title,
                    sid = sid,
                    pir = pir,
                    sizeName = sizeName,
                    createTime = tParse.ParseCreateTime(dateStr, "MMM. dd'th'"),
                    parselink = $"{host}/1337x/parsemagnet?url={HttpUtility.UrlEncode(url)}"
                });
            }

            return torrents;
        }
        #endregion
    }
}
