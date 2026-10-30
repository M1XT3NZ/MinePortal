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
                       background: #121417;
                       color: #E8EAED;
                       font-family: Segoe UI, sans-serif;
                       font-size: 14px;
                       line-height: 1.5;
                       overflow-x: hidden;
                     }
                     body { padding: 16px; box-sizing: border-box; max-width: 100%; }
                     a { color: #9EC1FF; }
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
}
