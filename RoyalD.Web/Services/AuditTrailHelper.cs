using Microsoft.Extensions.Caching.Memory;
using RoyalD.Web.Models;

namespace RoyalD.Web.Services
{
    public static class AuditTrailHelper
    {
        public sealed record LoginGeoInfo(string Lat, string Lng, string Area, string Device);
        private sealed record ActiveMenuVisit(int AuditLogId, string MenuKey, string MenuName, DateTime EnteredAtUtc);

        public static string GetClientIp(HttpContext? ctx)
        {
            if (ctx == null) return "";
            var forwarded = ctx.Request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (!string.IsNullOrWhiteSpace(forwarded))
                return forwarded.Split(',')[0].Trim();
            return ctx.Connection.RemoteIpAddress?.ToString() ?? "";
        }

        public static string GetDeviceSummary(HttpContext? ctx)
        {
            var ua = ctx?.Request.Headers["User-Agent"].FirstOrDefault() ?? "";
            if (string.IsNullOrWhiteSpace(ua)) return "Unknown Device";

            string os = ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase) ? "iPhone"
                      : ua.Contains("iPad", StringComparison.OrdinalIgnoreCase) ? "iPad"
                      : ua.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Android"
                      : ua.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows PC"
                      : ua.Contains("Mac OS", StringComparison.OrdinalIgnoreCase) ? "Mac"
                      : "Other";

            string browser = ua.Contains("Edg/", StringComparison.OrdinalIgnoreCase) ? "Edge"
                           : ua.Contains("Chrome/", StringComparison.OrdinalIgnoreCase) ? "Chrome"
                           : ua.Contains("Safari/", StringComparison.OrdinalIgnoreCase) && !ua.Contains("Chrome/", StringComparison.OrdinalIgnoreCase) ? "Safari"
                           : ua.Contains("Firefox/", StringComparison.OrdinalIgnoreCase) ? "Firefox"
                           : "Browser";

            return $"{os} ({browser})";
        }

        public static string GetThaiMenuName(string controller, string action, string username)
        {
            var c = (controller ?? "").ToLowerInvariant();
            var a = (action ?? "").ToLowerInvariant();

            return (c, a) switch
            {
                ("dashboard", "comparison") => "กระดานเปรียบเทียบ 3 ส่วน",
                ("dashboard", _) => "แดชบอร์ดบริหาร",
                ("customer", _) => "ข้อมูลลูกค้า",
                ("salesbill", "ordersummary") => username.Equals("MTRD", StringComparison.OrdinalIgnoreCase) ? "สรุปคำสั่งซื้อ MT" : "สรุปคำสั่งซื้อ",
                ("salesbill", "detail") => "รายละเอียดบิลขาย",
                ("salesbill", _) => "รายการบิลขาย",
                ("salesreport", "customerproduct") => "รายการขายรายลูกค้า",
                ("salesreport", "productgroupsales") => "รายงานผู้แทนขายแยกตามกลุ่มสินค้า",
                ("salesreport", "customerpurchasesummary") => "สรุปยอดซื้อรายลูกค้า",
                ("salesreport", _) => "รายงานการขาย",
                ("debtor", "detail") => "รายละเอียดการ์ดลูกหนี้",
                ("debtor", _) => "การ์ดลูกหนี้ค้างชำระ",
                ("creditnote", _) => "ใบลดหนี้",
                ("audit", _) => "ประวัติการใช้งาน (Audit Log)",
                ("upload", _) => "อัปโหลดข้อมูล",
                ("report", _) => "รายงาน",
                _ => $"{controller}/{action}"
            };
        }

        public static void CacheLoginGeo(IMemoryCache cache, string username, string sessionToken, string lat, string lng, string area, string device)
        {
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(sessionToken)) return;
            cache.Set($"LoginGeo_{username}_{sessionToken}", new LoginGeoInfo(lat, lng, area, device), TimeSpan.FromHours(12));
        }

        public static async Task RecordMenuVisitAsync(
            AppDbContext db,
            IMemoryCache cache,
            HttpContext ctx,
            string username,
            int? userId,
            string sessionToken,
            string controller,
            string action)
        {
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(sessionToken)) return;

            var menuKey = $"{controller.ToLowerInvariant()}/{action.ToLowerInvariant()}";
            var menuName = GetThaiMenuName(controller, action, username);
            var cacheKey = $"MenuVisit_{username}_{sessionToken}";
            var nowUtc = DateTime.UtcNow;
            var nowThai = TimeHelper.ToThaiTime(nowUtc);

            if (cache.TryGetValue(cacheKey, out ActiveMenuVisit? prev) && prev != null)
            {
                if (prev.MenuKey == menuKey && (nowUtc - prev.EnteredAtUtc).TotalSeconds < 10)
                    return;

                var prevLog = await db.AuditLogs.FindAsync(prev.AuditLogId);
                if (prevLog != null)
                {
                    int mins = (int)Math.Max(0, Math.Round((nowUtc - prev.EnteredAtUtc).TotalMinutes));
                    prevLog.DurationMinutes = mins;
                    prevLog.Detail = $"{prevLog.Detail} | ออก: {nowThai:HH:mm:ss} (ใช้เวลา {mins} นาที)";
                }
            }

            cache.TryGetValue($"LoginGeo_{username}_{sessionToken}", out LoginGeoInfo? geo);
            string ip = GetClientIp(ctx);
            string device = geo?.Device ?? GetDeviceSummary(ctx);
            string area = !string.IsNullOrEmpty(geo?.Area) ? geo!.Area : "ใช้ตำแหน่งจาก Login";

            var newLog = new AuditLog
            {
                UserId = userId,
                Username = username,
                Action = "MENU_VISIT",
                Detail = $"เข้าเมนู: {menuName} | เวลาเข้า: {nowThai:dd/MM/yyyy HH:mm:ss} | อุปกรณ์: {device}",
                Latitude = geo?.Lat ?? "",
                Longitude = geo?.Lng ?? "",
                Area = area,
                IPAddress = ip,
                CreatedAt = nowUtc
            };

            db.AuditLogs.Add(newLog);
            await db.SaveChangesAsync();

            cache.Set(cacheKey, new ActiveMenuVisit(newLog.Id, menuKey, menuName, nowUtc), TimeSpan.FromHours(12));
        }

        public static async Task CloseLastMenuVisitAsync(AppDbContext db, IMemoryCache cache, string username, string? sessionToken)
        {
            if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(sessionToken)) return;

            var cacheKey = $"MenuVisit_{username}_{sessionToken}";
            if (cache.TryGetValue(cacheKey, out ActiveMenuVisit? prev) && prev != null)
            {
                var nowUtc = DateTime.UtcNow;
                var nowThai = TimeHelper.ToThaiTime(nowUtc);
                var prevLog = await db.AuditLogs.FindAsync(prev.AuditLogId);
                if (prevLog != null && !prevLog.DurationMinutes.HasValue)
                {
                    int mins = (int)Math.Max(0, Math.Round((nowUtc - prev.EnteredAtUtc).TotalMinutes));
                    prevLog.DurationMinutes = mins;
                    prevLog.Detail = $"{prevLog.Detail} | ออก: {nowThai:HH:mm:ss} (ใช้เวลา {mins} นาที)";
                    await db.SaveChangesAsync();
                }
                cache.Remove(cacheKey);
            }
        }
    }
}
