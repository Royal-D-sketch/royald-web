using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RoyalD.Web.Models;

namespace RoyalD.Web.Services
{
    public class PageAccessFilter : IAsyncActionFilter
    {
        private readonly AppDbContext _db;
        private readonly IMemoryCache _cache;

        public PageAccessFilter(AppDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var user = context.HttpContext.User;
            if (user.Identity?.IsAuthenticated == true)
            {
                var controller = context.RouteData.Values["controller"]?.ToString()?.ToLower() ?? "";
                var action = context.RouteData.Values["action"]?.ToString()?.ToLower() ?? "";
                var authUsername = user.Identity.Name ?? "";

                // บังคับเปลี่ยนรหัสผ่านครั้งแรกสำหรับ MT, MT1-MT5 (ตั้งแต่ 24/12/2026 00:00 น.)
                if (controller != "account" && DebtStatusPermissionHelper.IsFirstLoginPasswordChangeTarget(authUsername))
                {
                    bool mustChangePwd = await _cache.GetOrCreateAsync($"must_change_pwd_{authUsername.ToLower()}", async entry =>
                    {
                        entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                        var dbUser = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username.ToLower() == authUsername.ToLower());
                        return DebtStatusPermissionHelper.ShouldEnforcePasswordChange(dbUser);
                    });

                    if (mustChangePwd)
                    {
                        context.Result = new RedirectToActionResult("ChangePassword", "Account", null);
                        return;
                    }
                }

                if (user.IsInRole("admin") || user.IsInRole("Admin") || (user.Identity?.Name?.ToLower() == "admin") || (user.Identity?.Name?.ToLower() == "art") || ((user.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "").ToLower() == "admin"))
                {
                    await TrackMenuVisitAsync(context, user);
                    await next();
                    return;
                }

                // ข้าม Account controller (Login, Logout, AccessDenied, ForceLogout) และ Home
                if (controller == "account" || controller == "home")
                {
                    await next();
                    return;
                }

                var pos = user.FindFirst("Position")?.Value ?? "";
                var repCode = user.FindFirst("SalesRepCode")?.Value;
                bool isSalesRepUser = pos == "ผู้แทนขาย" || pos == "พนักงานขาย" || pos.Contains("ผู้แทน") || pos.Contains("พนักงานขาย") || pos.Equals("sale", StringComparison.OrdinalIgnoreCase) || pos.Equals("Supervisor", StringComparison.OrdinalIgnoreCase) || !string.IsNullOrWhiteSpace(repCode);

                if (isSalesRepUser && (action.StartsWith("export", StringComparison.OrdinalIgnoreCase) || action.Contains("export", StringComparison.OrdinalIgnoreCase)))
                {
                    context.Result = new ForbidResult();
                    return;
                }

                // Cache lookup for 5 minutes to make page clicks blazing fast while reflecting changes quickly
                var username = user.Identity.Name ?? "";
                var (role, allowedPages) = await _cache.GetOrCreateAsync($"user_perm_{username}", async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
                    var dbUser = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username.ToLower() == username.ToLower());
                    return (dbUser?.Role ?? "user", dbUser?.AllowedPages ?? "");
                });

                if (role?.ToLower() == "admin" || username.ToLower() == "admin" || username.ToLower() == "art")
                {
                    await TrackMenuVisitAsync(context, user);
                    await next();
                    return;
                }

                var allowedList = (allowedPages ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries)
                                               .Select(p => p.Trim().ToLower())
                                               .ToList();

                bool isAllowed = false;
                if (controller == "dashboard" && allowedList.Contains("dashboard")) isAllowed = true;
                else if (controller == "customer") isAllowed = true;
                else if (controller == "salesbill" && (action == "ordersummary" || action == "exportordersummaryexcel" || action == "exportordersummarypdf"))
                {
                    isAllowed = allowedList.Contains("ordersummary");
                }
                else if (controller == "salesbill" && allowedList.Contains("salesbill")) isAllowed = true;
                else if (controller == "creditnote")
                {
                    if (allowedList.Contains("creditnote")) isAllowed = true;
                }
                else if (controller == "salesreport")
                {
                    if (action == "customerproduct")
                    {
                        if (allowedList.Contains("customerproduct") || allowedList.Contains("salesbill") || pos.Contains("ผู้แทน") || pos.Contains("พนักงานขาย"))
                        {
                            isAllowed = true;
                        }
                    }
                    else if (action == "productgroupsales")
                    {
                        if (allowedList.Contains("productgroupsales"))
                        {
                            isAllowed = true;
                        }
                    }
                    else if (action == "customerpurchasesummary")
                    {
                        if (allowedList.Contains("customerpurchasesummary")) isAllowed = true;
                    }
                    else if (allowedList.Contains("salesreport") || allowedList.Contains("report"))
                    {
                        isAllowed = true;
                    }
                }
                else if (controller == "report")
                {
                    if (action == "waitinggoods" && (allowedList.Contains("waitinggoods") || allowedList.Contains("waitinggoodsreport"))) isAllowed = true;
                    else if (action == "returnnotes" && allowedList.Contains("returnnotes")) isAllowed = true;
                    else if (action == "returnedtoaccount" || action == "returntodelivery" || action == "exportreturnedtoaccountexcel" || action == "exportreturnedtoaccountpdf")
                    {
                        if (allowedList.Contains("returnedtoaccount") || 
                            allowedList.Contains("report") || 
                            pos.Contains("หัวหน้า") || 
                            pos.Contains("ผู้บริหาร") || 
                            username.Equals("nid", StringComparison.OrdinalIgnoreCase) || 
                            (user.FindFirst("FullName")?.Value ?? "").Contains("วนิดา") ||
                            user.FindFirst("CanManageReturnedBills")?.Value == "true")
                        {
                            isAllowed = true;
                        }
                    }
                    else if (allowedList.Contains("report") || allowedList.Contains("salesreport")) isAllowed = true;
                }
                else if (controller == "debtor")
                {
                    if (action == "cancelled" && (allowedList.Contains("cancelled") || allowedList.Contains("debtorcancelled"))) isAllowed = true;
                    else if (action == "history" && (allowedList.Contains("debtorhistory") || allowedList.Contains("history"))) isAllowed = true;
                    else if (action == "baddebt" && allowedList.Contains("baddebt")) isAllowed = true;
                    else if (action == "installment" && allowedList.Contains("installment")) isAllowed = true;
                    else if (allowedList.Contains("debtor")) isAllowed = true;
                }
                else if (controller == "debtorcard" && allowedList.Contains("debtor")) isAllowed = true;
                else if (controller == "audit" && allowedList.Contains("audit")) isAllowed = true;
                else if (controller == "upload" && (allowedList.Contains("upload") || allowedList.Contains("uploadsalesbill") || allowedList.Contains("uploaddebtor") || allowedList.Contains("uploadreceipt"))) isAllowed = true;
                else if ((controller == "users" || controller == "usermanagement" || (controller == "account" && (action == "users" || action == "createuser" || action == "edituser"))) && allowedList.Contains("users")) isAllowed = true;

                if (!isAllowed)
                {
                    context.Result = new RedirectToActionResult("Index", "Home", null);
                    return;
                }

                await TrackMenuVisitAsync(context, user);
            }

            await next();
        }

        private async Task TrackMenuVisitAsync(ActionExecutingContext context, System.Security.Claims.ClaimsPrincipal user)
        {
            try
            {
                var req = context.HttpContext.Request;
                if (!HttpMethods.IsGet(req.Method)) return;
                if (req.Headers["X-Requested-With"] == "XMLHttpRequest") return;

                var controller = context.RouteData.Values["controller"]?.ToString() ?? "";
                var action = context.RouteData.Values["action"]?.ToString() ?? "";
                var cLower = controller.ToLowerInvariant();
                var aLower = action.ToLowerInvariant();

                if (cLower == "account" || cLower == "home") return;
                if (aLower.Contains("export") || aLower.Contains("check") || aLower == "ping") return;

                var username = user.Identity?.Name ?? "";
                var sessionToken = user.FindFirst("SessionToken")?.Value ?? "";
                int? userId = int.TryParse(user.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var uid) ? uid : null;

                await AuditTrailHelper.RecordMenuVisitAsync(_db, _cache, context.HttpContext, username, userId, sessionToken, controller, action);
            }
            catch { }
        }
    }
}