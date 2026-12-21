using System.Net;
using Microsoft.Playwright;

static class Renderer
{
    const string Base = """
*{box-sizing:border-box;margin:0}body{font-family:Cairo,sans-serif;color:#000;font-size:10.5pt;line-height:1.7;-webkit-print-color-adjust:exact}
h1{font-size:30pt;line-height:1.4;margin-bottom:8mm}.en{text-align:left;font-weight:700;unicode-bidi:plaintext}.ar{color:#333;margin-bottom:2mm}
pre{direction:ltr;text-align:left;white-space:pre-wrap;background:#f2f2f2;padding:3mm;margin:2mm 0;font-size:9pt}
.tag{display:inline-block;font-size:8.5pt;font-weight:700;padding:0 3mm;margin-bottom:2mm}h3{font-size:10.5pt;margin-top:2mm}
p,pre{break-inside:avoid}h3,.tag{break-after:avoid}.plain{white-space:pre-wrap;unicode-bidi:plaintext}
""";
    const string A = """
article{border-top:2pt solid #000;padding:4mm 0 7mm}.tag{background:#1a3fd6;color:#fff}
.qa{display:grid;grid-template-columns:1fr 1fr;gap:7mm}.ans{background:#f2f2f2;padding:3mm}.exam{margin-top:3mm;border-top:.5pt solid #999}
""";
    const string B = """
h1{color:#1a3fd6;text-align:center}article{display:grid;grid-template-columns:32mm 1fr;gap:6mm;padding:6mm 0;border-bottom:.5pt solid #000}
.tag{color:#1a3fd6;font-size:11pt;padding:0;display:block}.ans{margin-top:2mm;padding-top:2mm;border-top:2pt dashed #1a3fd6}.exam{margin-top:3mm;font-size:9.5pt}
""";

    static string E(string s) => WebUtility.HtmlEncode(s); // تنظيف كل نص راجع من الـ AI
    static string Lines(Pair[] l) => string.Concat(l.Select(p => $"<p class=\"en\" dir=\"ltr\">{E(p.En)}</p><p class=\"ar\">{E(p.Ar)}</p>"));

    static string Card(Item q)
    {
        var question = q.Kind == "question";
        var code = q.Code.Length > 0 ? $"<pre>{E(q.Code)}</pre>" : "";
        var check = q.AnswerFromFile ? "" : " (مش من الملف، راجعها)";
        var exam = string.Concat(q.Exam.Select(x => $"<p class=\"plain\"><b>{E(x.Type)}:</b> {E(x.Question)}</p><p class=\"plain\">الإجابة: {E(x.Answer)}</p>"));
        return $"<article><div><span class=\"tag\">{E(q.Topic)}</span></div><div><div class=\"qa\">" +
            $"<div><h3>{(question ? "السؤال" : "المعلومة")}</h3>{Lines(q.Lines)}{code}</div>" +
            $"<div class=\"ans\"><h3>{(question ? "الإجابة" : "الخلاصة")}{check}</h3>{Lines(q.Answer)}</div></div>" +
            $"<h3>ليه صح</h3><p>{E(q.Why)}</p><h3>معناه إيه</h3><p>{E(q.Meaning)}</p><h3>بيتسأل ليه</h3><p>{E(q.Reason)}</p>" +
            $"<div class=\"exam\"><h3>ممكن ييجي في الامتحان كده</h3>{exam}</div></div></article>";
    }

    static string Fonts()
    {
        var ranges = new[] { ("arabic", "U+0600-06FF,U+0750-077F,U+08A0-08FF,U+200C-200F,U+FB50-FDFF,U+FE70-FEFF"), ("latin", "U+0000-00FF,U+2000-200B,U+2010-206F,U+2190-22FF") };
        return string.Concat(from r in ranges
            from w in new[] { 400, 700 }
            let data = Convert.ToBase64String(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "fonts", $"cairo-{r.Item1}-{w}-normal.woff2")))
            select $"@font-face{{font-family:Cairo;font-weight:{w};src:url(data:font/woff2;base64,{data}) format('woff2');unicode-range:{r.Item2}}}");
    }

    public static async Task<Dictionary<string, byte[]>> Render(string course, List<Item> items)
    {
        using var playwright = await Playwright.CreateAsync();
        await using var browser = await playwright.Chromium.LaunchAsync();
        var fonts = Fonts();
        var cards = string.Concat(items.Select(Card));
        var output = new Dictionary<string, byte[]>();
        foreach (var (name, css) in new[] { ("a", A), ("b", B) })
        {
            await using var context = await browser.NewContextAsync(new() { JavaScriptEnabled = false });
            var page = await context.NewPageAsync();
            await page.RouteAsync("**/*", r => r.Request.Url.StartsWith("data:") ? r.ContinueAsync() : r.AbortAsync());
            await page.SetContentAsync($"<!doctype html><html lang=\"ar\" dir=\"rtl\"><meta charset=\"utf-8\"><style>{fonts}{Base}{css}</style><body><h1>{E(course)}</h1>{cards}");
            await page.EvaluateAsync("() => document.fonts.ready");
            output[name] = await page.PdfAsync(new() { Format = "A4", PrintBackground = true, Margin = new() { Top = "14mm", Bottom = "14mm", Left = "12mm", Right = "12mm" } });
        }
        return output;
    }
}
