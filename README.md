# ملف المذاكرة (C#)

محتاج .NET 10 SDK وإضافة C# Dev Kit في VS Code.

    dotnet build
    dotnet run -- install-browser
    dotnet user-secrets set ANTHROPIC_API_KEY "المفتاح"
    dotnet run

افتح http://localhost:3000
على Linux لو Chromium طلب مكتبات ناقصة: `npx playwright install-deps chromium`

## النشر
- متغيرات البيئة على السيرفر: `ANTHROPIC_API_KEY` و`APP_ORIGIN=https://your-domain.com`
- `dotnet publish -c Release -o out` ثم شغّل `dotnet StudyPdf.dll` من جوه `out`
- غيّر الدومين في `Caddyfile` وشغّل `caddy run` (HTTPS تلقائي).

## حدود
السكان والصور مش بتتقري، والنتيجة وعداد الطلبات في الذاكرة فبيتمسحوا لو السيرفر اتقفل.
