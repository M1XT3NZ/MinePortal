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
                       background: #141414;
                       color: #EAEAEA;
                       font-family: Segoe UI, sans-serif;
                       font-size: 14px;
                       line-height: 1.5;
                       overflow-x: hidden;
                     }
                     body { padding: 16px; box-sizing: border-box; max-width: 100%; }
                     a { color: #EAEAEA; text-decoration: underline; }
                     h1, h2, h3, h4 { color: #FFFFFF; font-weight: 600; }
                     .patch-notes-heading {
                       margin-top: 28px;
                       padding-top: 16px;
                       border-top: 1px solid #2E2E2E;
                       font-size: 16px;
                       letter-spacing: 0.04em;
                       text-transform: uppercase;
                       color: #A3A3A3;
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
