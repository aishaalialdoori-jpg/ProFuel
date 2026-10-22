using System.Net;

namespace ProFuel.Services
{
    public static class EmailTemplates
    {
        public static string Build(string heading, string message, string buttonText,
                                   string buttonUrl, string footerNote, bool rtl)
        {
            var dir = rtl ? "rtl" : "ltr";
            var align = rtl ? "right" : "left";

            var h = WebUtility.HtmlEncode(heading);
            var m = WebUtility.HtmlEncode(message);
            var b = WebUtility.HtmlEncode(buttonText);
            var u = WebUtility.HtmlEncode(buttonUrl);
            var f = WebUtility.HtmlEncode(footerNote);

            return $@"<!DOCTYPE html>
<html dir='{dir}'>
<body style='margin:0;padding:0;background:#FAF7F2;font-family:Arial,Tahoma,sans-serif;color:#111111;'>
  <table width='100%' cellpadding='0' cellspacing='0' style='background:#FAF7F2;'>
    <tr><td align='center' style='padding:24px 12px;'>
      <table width='560' cellpadding='0' cellspacing='0' style='max-width:560px;width:100%;background:#ffffff;border-radius:12px;overflow:hidden;'>
        <tr><td align='center' style='background:#0D0D0D;padding:22px;font-size:30px;font-weight:bold;letter-spacing:2px;'>
          <span style='color:#ffffff;'>PRO</span><span style='color:#FF5A1F;'>FUEL</span>
        </td></tr>
        <tr><td style='padding:32px 28px;text-align:{align};'>
          <h2 style='margin:0 0 14px 0;font-size:22px;'>{h}</h2>
          <p style='margin:0 0 24px 0;font-size:15px;line-height:1.6;'>{m}</p>
          <p style='margin:0 0 24px 0;text-align:center;'>
            <a href='{u}' style='display:inline-block;background:#FF5A1F;color:#0D0D0D;font-weight:bold;text-decoration:none;padding:14px 28px;border-radius:8px;'>{b}</a>
          </p>
          <p style='margin:0 0 6px 0;font-size:12px;color:#6B7280;'>{f}</p>
          <p style='margin:0;font-size:12px;color:#6B7280;word-break:break-all;'>{u}</p>
        </td></tr>
      </table>
    </td></tr>
  </table>
</body>
</html>";
        }
    }
}