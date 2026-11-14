namespace MinePortal.Helpers;

public static class OverviewHtmlDocument
{
    public const string ImageFitCssRule = "img, video, iframe { max-width: 100% !important; height: auto !important; }";

    public static string Wrap(string? bodyHtml, string title = "Overview")
    {
        var safeBody = string.IsNullOrWhiteSpace(bodyHtml)
            ? "<p>No overview description is available for this instance.</p>"
            : bodyHtml;

        return $$"""
                 <!DOCTYPE html>
                 <html>
                 <head>
                   <meta charset="utf-8" />
                   <meta name="viewport" content="width=device-width, initial-scale=1" />
                   <title>{{System.Net.WebUtility.HtmlEncode(title)}}</title>
                   <style>
                     html, body {
                       margin: 0;
                       padding: 0;
                       background: #13151D;
                       color: #D7D9E4;
                       font-family: Inter, Segoe UI, sans-serif;
                       font-size: 14px;
                       line-height: 1.5;
                       overflow-x: hidden;
                     }
                     body { padding: 20px 24px; box-sizing: border-box; max-width: 100%; }
                     img { border-radius: 10px; }
                     code { background: #1D2030; border-radius: 6px; padding: 1px 6px; }
                     hr { border: 0; border-top: 1px solid #262A3B; }
                     a { color: #C4B5FD; text-decoration: none; border-bottom: 1px solid #5B4A9E; }
                     h1, h2, h3, h4 { color: #FFFFFF; font-weight: 650; letter-spacing: -0.01em; }
                     .patch-notes-heading {
                       margin-top: 28px;
                       padding-top: 16px;
                       border-top: 1px solid #262A3B;
                       font-size: 16px;
                       letter-spacing: 0.04em;
                       text-transform: uppercase;
                       color: #A78BFA;
                     }
                     {{ImageFitCssRule}}
                     table { max-width: 100% !important; width: 100% !important; table-layout: fixed; }
                     pre, code { white-space: pre-wrap; word-break: break-word; max-width: 100%; }
                     * { box-sizing: border-box; }
                   </style>
                 </head>
                 <body>
                 {{safeBody}}
                 </body>
                 </html>
                 """;
    }

    public static string ToPlainText(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = System.Text.RegularExpressions.Regex.Replace(
            html,
            "<script[\\s\\S]*?</script>",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(
            text,
            "<style[\\s\\S]*?</style>",
            string.Empty,
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, "<br\\s*/?>", "\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, "</p>", "\n\n", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]+>", string.Empty);
        return System.Net.WebUtility.HtmlDecode(text).Trim();
    }
}
