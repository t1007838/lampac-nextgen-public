using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace JacRed.Controllers
{
    [AllowAnonymous]
    [Route("eztv/[action]")]
    public class EztvController : JacBaseController
    {
        #region search
        public static Task<bool> search(string host, ConcurrentBag<TorrentDetails> torrents, string query, string[] cats)
        {
            if (!jackett.Eztv.enable || jackett.Eztv.showdown)
                return Task.FromResult(false);

            return Joinparse(torrents, () => parsePage(host, query, cats));
        }
        #endregion


        #region parseMagnet
        async public Task<ActionResult> parseMagnet(string url)
        {
            if (!jackett.Eztv.enable || ModInit.conf.disableJackett)
                return Content("disable");

            var proxyManager = new ProxyManager("eztv", jackett.Eztv);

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
            var proxyManager = new ProxyManager("eztv", jackett.Eztv);

            string html = await Http.Get($"{jackett.Eztv.host}/search/{HttpUtility.UrlEncode(query)}", proxy: proxyManager.Get(), timeoutSeconds: jackett.timeoutSeconds);

            if (html == null || !html.Contains("forum_header_border"))
            {
                consoleErrorLog("eztv");
                proxyManager.Refresh();
                return null;
            }

            var torrents = new List<TorrentDetails>();

            foreach (string row in html.Split("<tr name=\"hover\"").Skip(1))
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
                string magnet = Match("href=\"(magnet:\\?xt=[^\"]+)\"");
                string detailLink = Match("class=\"epinfo\">\\s*<a href=\"([^\"]+)\"");

                if (string.IsNullOrWhiteSpace(detailLink))
                    detailLink = Match("href=\"(/ep/[^\"]+)\"");

                string title = Match("class=\"epinfo\">\\s*<a[^>]+>([^<]+)</a>");

                if (string.IsNullOrWhiteSpace(title))
                    title = Match("href=\"/ep/[^\"]+\" [^>]*title=\"([^\"]+)\"");

                string _sid = Match("class=\"seeds[^\"]*\">([0-9,]+)");
                string sizeName = Match("class=\"forum_thread_post\">([0-9\\.]+ [A-Za-z]+)");

                if (string.IsNullOrWhiteSpace(title))
                    continue;

                string url = !string.IsNullOrWhiteSpace(detailLink) ? $"{jackett.Eztv.host}{detailLink}" : null;
                #endregion

                #region types — EZTV is serial-only
                string[] types = new string[] { "serial" };

                if (cats != null)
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

                int.TryParse(_sid?.Replace(",", ""), out int sid);

                torrents.Add(new TorrentDetails()
                {
                    trackerName = "eztv",
                    types = types,
                    url = url,
                    title = title,
                    sid = sid,
                    sizeName = sizeName,
                    magnet = magnet,
                    parselink = !string.IsNullOrWhiteSpace(magnet) ? null : (url != null ? $"{host}/eztv/parsemagnet?url={HttpUtility.UrlEncode(url)}" : null)
                });
            }

            return torrents;
        }
        #endregion
    }
}
