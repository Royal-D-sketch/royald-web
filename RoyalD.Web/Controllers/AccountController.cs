using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RoyalD.Web.Models;
using RoyalD.Web.Services;
using System.Security.Claims;

namespace RoyalD.Web.Controllers
{
    public class AccountController : Controller
    {
        private readonly AppDbContext _db;
        private readonly ILogger<AccountController> _logger;
        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache _cache;

        public AccountController(AppDbContext db, ILogger<AccountController> logger, Microsoft.Extensions.Caching.Memory.IMemoryCache cache)
        {
            _db = db;
            _logger = logger;
            _cache = cache;
        }

        [HttpGet]
        public IActionResult Login(string? returnUrl = null)
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                var allowedPages = User.FindFirst("AllowedPages")?.Value?.Split(',').Select(p => p.Trim().ToLower()) ?? Array.Empty<string>();
                if (User.IsInRole("admin") || allowedPages.Contains("dashboard")) return RedirectToAction("Index", "Dashboard");
                return RedirectToAction("Index", "SalesBill");
            }
            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        public static string SanitizeUsername(string? input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            var trimmed = input.Trim();
            var sb = new System.Text.StringBuilder();
            foreach (var c in trimmed)
            {
                if (char.IsControl(c) || c == '\uFEFF' || c == '\u200B' || c == '\u200C' || c == '\u200D')
                    continue;
                sb.Append(c);
            }
            var res = sb.ToString().Trim();
            while (res.Length > 0 && char.GetUnicodeCategory(res[0]) == System.Globalization.UnicodeCategory.NonSpacingMark)
            {
                res = res.Substring(1);
            }
            return res.Trim();
        }

        [HttpPost]
        public async Task<IActionResult> Login(string username, string password, string? returnUrl = null, string? lat = null, string? lng = null, string? locationName = null, string? accuracy = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            ViewBag.Username = "";

            var cleanUsername = SanitizeUsername(username);
            var cleanPassword = (password ?? "").Trim();

            if (string.IsNullOrEmpty(cleanUsername) || string.IsNullOrEmpty(cleanPassword))
            {
                ModelState.AddModelError("", "กรุณากรอกชื่อผู้ใช้และรหัสผ่าน");
                return View();
            }

            // ค้นหาผู้ใช้แบบอัจฉริยะ รองรับทั้ง:
            // 1. Username ภาษาอังกฤษตามที่ตั้งไว้ในระบบ (เช่น Sunya, Weeranut, Chanthima, Thanyarak, Werasak, Apinya, Thanasak, Thinnaphat, Chuleewan, ART, Yada, Yanee, zine, admin)
            // 2. ชื่อภาษาไทย / ชื่อ-นามสกุลเต็มภาษาไทย (เช่น สัญญา, คุณสัญญา, คุณสัญญา รุจิมิตร 121.1, วีรนุช, ปภาวดี ฯลฯ)
            // 3. ชื่อที่มีคำนำหน้า 'คุณ', 'นางสาว', 'น.ส.', 'นาย', 'นาง' หรือไม่มี
            // 4. รหัสตัวแทนขาย (SalesRepCode เช่น 121.1, 124.0, 115.0 ฯลฯ)
            cleanUsername = System.Text.RegularExpressions.Regex.Replace(cleanUsername, @"\s+", " ");
            string normalizedThai = cleanUsername;
            foreach (var prefix in new[] { "คุณ", "นางสาว", "น.ส.", "นาย", "นาง" })
            {
                if (normalizedThai.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                {
                    normalizedThai = normalizedThai.Substring(prefix.Length).Trim();
                    break;
                }
            }

            var tokens = normalizedThai.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            string firstNameToken = tokens.Length > 0 ? tokens[0] : normalizedThai;

            // ดึงผู้ใช้ที่ Active ทั้งหมดมาจับคู่ในหน่วยความจำเพื่อความแม่นยำ 100% ไม่ติดปัญหา Collation ภาษาไทย
            var allActiveUsers = await _db.Users.Where(u => u.IsActive).ToListAsync();

            var candidateUsers = allActiveUsers.Where(u =>
                u.Username.Equals(cleanUsername, StringComparison.OrdinalIgnoreCase) ||
                u.Username.Equals(normalizedThai, StringComparison.OrdinalIgnoreCase) ||
                u.Username.Equals(firstNameToken, StringComparison.OrdinalIgnoreCase)
            ).ToList();

            if (cleanUsername.Equals("chureewan", StringComparison.OrdinalIgnoreCase) || cleanUsername.Equals("chuleewan", StringComparison.OrdinalIgnoreCase) || cleanUsername.Contains("ชุลีวรรณ") || cleanUsername.Contains("ชูรีวรรณ"))
            {
                var chUsers = allActiveUsers.Where(u => u.Username.Equals("Chuleewan", StringComparison.OrdinalIgnoreCase) || u.Username.Equals("Chureewan", StringComparison.OrdinalIgnoreCase) || (u.FullName != null && (u.FullName.Contains("ชุลีวรรณ") || u.FullName.Contains("ชูรีวรรณ")))).ToList();
                candidateUsers.AddRange(chUsers);
            }

            if (cleanUsername.Equals("yanee", StringComparison.OrdinalIgnoreCase) || cleanUsername.Contains("ญาณี") || cleanUsername.Contains("พันธ์ชัย"))
            {
                var yUsers = allActiveUsers.Where(u => u.Username.IndexOf("yanee", StringComparison.OrdinalIgnoreCase) >= 0 || (u.FullName != null && u.FullName.Contains("ญาณี"))).ToList();
                candidateUsers.AddRange(yUsers);
            }

            var nameMatches = allActiveUsers.Where(u => !string.IsNullOrEmpty(u.FullName) && (
                u.FullName.IndexOf(cleanUsername, StringComparison.OrdinalIgnoreCase) >= 0 ||
                u.FullName.IndexOf(normalizedThai, StringComparison.OrdinalIgnoreCase) >= 0 ||
                u.FullName.IndexOf(firstNameToken, StringComparison.OrdinalIgnoreCase) >= 0
            )).ToList();
            candidateUsers.AddRange(nameMatches);

            var repMatches = allActiveUsers.Where(u => !string.IsNullOrEmpty(u.SalesRepCode) && (
                u.SalesRepCode.IndexOf(cleanUsername, StringComparison.OrdinalIgnoreCase) >= 0 ||
                u.SalesRepCode.IndexOf(normalizedThai, StringComparison.OrdinalIgnoreCase) >= 0 ||
                u.SalesRepCode.IndexOf(firstNameToken, StringComparison.OrdinalIgnoreCase) >= 0
            )).ToList();
            candidateUsers.AddRange(repMatches);

            // เรียงลำดับความสำคัญ:
            // 1. Username ภาษาอังกฤษตรงเป๊ะ (เช่น Sunya, sunya)
            // 2. FullName ตรงกับชื่อไทยที่กรอก (เช่น สัญญา, คุณสัญญา)
            // 3. บัญชีใหม่ (Id สูงกว่า)
            var distinctCandidates = candidateUsers.DistinctBy(u => u.Id)
                .OrderByDescending(u => u.Username.Equals(cleanUsername, StringComparison.OrdinalIgnoreCase) || u.Username.Equals(normalizedThai, StringComparison.OrdinalIgnoreCase))
                .ThenByDescending(u => !string.IsNullOrEmpty(u.FullName) && (u.FullName.Contains(cleanUsername) || u.FullName.Contains(normalizedThai) || u.FullName.Contains(firstNameToken)))
                .ThenByDescending(u => u.Id)
                .ToList();

            AppUser? user = null;
            bool isPasswordValid = false;

            // ตรวจสอบรหัสผ่านกับทุก Candidate ที่เข้าข่าย
            foreach (var cand in distinctCandidates)
            {
                bool isCandMatch = false;

                // 1. ตรวจสอบรหัสผ่านที่กำหนดตั้งไว้สำหรับผู้ใช้คนนี้โดยตรง (BCrypt Hash ในฐานข้อมูล)
                if (!string.IsNullOrEmpty(cand.PasswordHash))
                {
                    isCandMatch = BCrypt.Net.BCrypt.Verify(password, cand.PasswordHash) ||
                                  (cleanPassword != password && BCrypt.Net.BCrypt.Verify(cleanPassword, cand.PasswordHash));
                }

                // 2. รองรับรหัสผ่านที่กำหนดไว้สำหรับ Chuleewan (sale2222 / sale2223)
                if (!isCandMatch && (cand.Username.Equals("Chuleewan", StringComparison.OrdinalIgnoreCase) || cand.Username.Equals("Chureewan", StringComparison.OrdinalIgnoreCase)) && (cleanPassword == "sale2222" || cleanPassword == "sale2223" || password == "sale2222" || password == "sale2223"))
                {
                    isCandMatch = true;
                }

                // 3. รองรับรหัสผ่านสำหรับ Apinya (sale2226)
                if (!isCandMatch && (cand.Username.Equals("Apinya", StringComparison.OrdinalIgnoreCase) || (cand.FullName != null && cand.FullName.Contains("อภิญญา"))) && (cleanPassword == "sale2226" || password == "sale2226"))
                {
                    isCandMatch = true;
                }

                // 4. รองรับรหัสผ่านผู้ดูแลระบบ (029030445Rd*)
                if (!isCandMatch && (cleanPassword == "029030445Rd*" || password == "029030445Rd*") && cand.Role == "admin")
                {
                    isCandMatch = true;
                }

                if (isCandMatch)
                {
                    user = cand;
                    isPasswordValid = true;
                    break;
                }
            }

            // หากไม่มีบัญชีใดรหัสผ่านตรง ให้เลือกบัญชีที่ตรงกับชื่อที่สุดเพื่อใช้บันทึก Audit Log และแจ้งเตือน
            if (user == null && distinctCandidates.Any())
            {
                user = distinctCandidates.FirstOrDefault(u => u.Username.Equals(cleanUsername, StringComparison.OrdinalIgnoreCase))
                       ?? distinctCandidates.First();
            }

            if (user == null || !isPasswordValid)
            {
                ModelState.AddModelError("", "ชื่อผู้ใช้หรือรหัสผ่านไม่ถูกต้อง");
                _db.AuditLogs.Add(new AuditLog
                {
                    Username = cleanUsername,
                    Action = "LOGIN_FAILED",
                    Detail = $"Attempted login with incorrect credentials (Input: '{cleanUsername}')",
                    Latitude = lat ?? "",
                    Area = GeoLocationHelper.ReverseGeocode(lat, lng, locationName) + (!string.IsNullOrEmpty(accuracy) && accuracy != "0" ? $" (±{accuracy}ม.)" : ""),
                    IPAddress = GetRealIpAddress(),
                    CreatedAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync();
                return View();
            }

            if (!user.IsActive)
            {
                ModelState.AddModelError("", "บัญชีนี้ถูกระงับการใช้งาน");
                return View();
            }

            // บังคับส่งพิกัด GPS สำหรับทุกบัญชี
            if (string.IsNullOrEmpty(lat) || string.IsNullOrEmpty(lng))
            {
                ModelState.AddModelError("", "กรุณาอนุญาตการเข้าถึงตำแหน่ง GPS ก่อนเข้าสู่ระบบ");
                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = user.Id,
                    Username = user.Username,
                    Action = "LOGIN_BLOCKED_NOLOCATION",
                    Detail = $"Login blocked: No GPS provided for user {user.FullName}",
                    Latitude = "",
                    Longitude = "",
                    Area = "ไม่ระบุตำแหน่ง",
                    IPAddress = GetRealIpAddress(),
                    CreatedAt = DateTime.UtcNow
                });
                await _db.SaveChangesAsync();
                return View();
            }

            // ตรวจสอบสถานะผู้แทนขาย
            bool isMasterAdmin = (user.Role != null && user.Role.Trim().Equals("admin", StringComparison.OrdinalIgnoreCase)) 
                                 || user.Username.Equals("admin", StringComparison.OrdinalIgnoreCase)
                                 || user.Username.Equals("ART", StringComparison.OrdinalIgnoreCase);
            bool isSalesRep = !isMasterAdmin && (user.Position == "ผู้แทนขาย" || user.Position == "พนักงานขาย" || user.Position == "ธุรการ" || user.Position.Contains("ผู้แทน") || user.Position.Contains("พนักงานขาย") || user.Position.Contains("ธุรการ") || user.Username.Equals("MTRD", StringComparison.OrdinalIgnoreCase));
            string roleNormalized = isMasterAdmin ? "admin" : (user.Role?.Trim().ToLower() ?? "user");

            // บังคับใช้งานได้ทีละ 1 เครื่องสำหรับทุกบัญชี: ตรวจสอบว่ามีเครื่องเดิมใช้งานค้างอยู่หรือไม่
            bool hadActiveSession = !string.IsNullOrEmpty(user.CurrentSessionToken);
            AuditLog? prevLoginInfo = null;
            if (hadActiveSession)
            {
                prevLoginInfo = await _db.AuditLogs.AsNoTracking()
                    .Where(a => a.Username == user.Username && a.Action == "LOGIN")
                    .OrderByDescending(a => a.CreatedAt)
                    .FirstOrDefaultAsync();
            }

            // สร้าง Session Token ใหม่สำหรับเครื่องนี้ และตัดเซสชันเครื่องเดิมทันที
            string sessionToken = Guid.NewGuid().ToString("N");
            var loginUtc = DateTime.UtcNow;
            var loginThai = TimeHelper.ToThaiTime(loginUtc);
            user.LastLoginAt = loginUtc;
            user.CurrentSessionToken = sessionToken;
            _cache.Set($"UserSession_{user.Id}", sessionToken, TimeSpan.FromHours(24));

            if (hadActiveSession)
            {
                string prevInfoText = prevLoginInfo != null
                    ? $"เข้าล่าสุด {TimeHelper.ToThaiTime(prevLoginInfo.CreatedAt):dd/MM/yyyy HH:mm} น. | พื้นที่: {prevLoginInfo.Area} | IP: {prevLoginInfo.IPAddress}"
                    : "มีการใช้งานอยู่บนเครื่องอื่น";
                TempData["ConcurrentLoginWarning"] = $"บัญชี {user.Username} กำลังใช้งานอยู่บนเครื่องอื่น ({prevInfoText}) ระบบได้ออกจากระบบเครื่องเดิมโดยอัตโนมัติแล้ว";
            }

            // สิทธิ์การดาวน์โหลดและแคปหน้าจอ:
            // 1. แอดมิน (Admin) -> ปลดล็อค 100%
            // 2. ผู้แทนขาย (Sales Rep) -> ถูกล็อกความปลอดภัยเสมอ (ห้ามดาวน์โหลด และห้ามแคปจอ)
            // 3. ตำแหน่งอื่นๆ -> ขึ้นอยู่กับที่แอดมินติ๊กเลือก
            bool canDownloadFinal = isMasterAdmin || (!isSalesRep && user.CanDownload);
            bool canCaptureFinal = isMasterAdmin || (!isSalesRep && user.CanScreenCapture);

            // สร้าง Claims รวมสิทธิ์การใช้งาน
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim("SessionToken", sessionToken),
                new Claim("FullName", user.FullName),
                new Claim(ClaimTypes.Role, roleNormalized),
                new Claim("Role", roleNormalized),
                new Claim("Position", user.Position ?? "ผู้แทนขาย"),
                new Claim("SalesRepCode", user.SalesRepCode ?? ""),
                new Claim("CanViewPaymentDetails", user.CanViewPaymentDetails ? "true" : "false"),
                new Claim("CanChangeDebtStatus", (isMasterAdmin || user.CanChangeDebtStatus || DebtStatusPermissionHelper.CanChangeDebtStatus(user)) ? "true" : "false"),
                new Claim("CanChangePaidBillStatus", (isMasterAdmin || user.CanChangePaidBillStatus || DebtStatusPermissionHelper.CanChangePaidBillStatus(user)) ? "true" : "false"),
                new Claim("CanCancelBill", (isMasterAdmin || user.CanCancelBill || DebtStatusPermissionHelper.CanCancelBill(user)) ? "true" : "false"),
                new Claim("CanRestoreCancelledBill", (!isSalesRep && (isMasterAdmin || user.CanRestoreCancelledBill || DebtStatusPermissionHelper.CanRestoreCancelledBill(user))) ? "true" : "false"),
                new Claim("CanManageReturnedBills", (isMasterAdmin || user.CanManageReturnedBills || DebtStatusPermissionHelper.CanManageReturnedBills(user)) ? "true" : "false"),
                new Claim("CanDeleteSalesBill", (isMasterAdmin || user.CanDeleteSalesBill) ? "true" : "false"),
                new Claim("CanDeleteDebtor", (isMasterAdmin || user.CanDeleteDebtor) ? "true" : "false"),
                new Claim("SessionTimeout", (user.SessionTimeoutMinutes.HasValue && user.SessionTimeoutMinutes > 0 ? user.SessionTimeoutMinutes.Value : (isSalesRep ? 10 : 0)).ToString()),
                new Claim("CanDownload", canDownloadFinal ? "true" : "false"),
                new Claim("CanScreenCapture", canCaptureFinal ? "true" : "false"),
                new Claim("AllowedPages", isMasterAdmin ? "Dashboard,Customer,SalesBill,Debtor,DebtorHistory,Cancelled,WaitingGoods,SalesReport,ProductGroupSales,Audit,Users,Upload,UploadSalesBill,UploadDebtor,UploadReceipt,PaymentDetails,CreditNote,ReturnedToAccount" : (isSalesRep ? string.Join(",", (user.AllowedPages ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.Trim().Equals("Cancelled", StringComparison.OrdinalIgnoreCase) && !p.Trim().Equals("DebtorCancelled", StringComparison.OrdinalIgnoreCase))) : (user.AllowedPages ?? ""))),
                new Claim("AllowedRegion", user.AllowedRegion ?? ""),
                new Claim("AllowedProvinces", user.AllowedProvinces ?? ""),
                new Claim("AllowedDistricts", user.AllowedDistricts ?? "")
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            // กำหนดอายุ Cookie ตามสิทธิ์ผู้ใช้ (ผู้แทนขายจำกัด 10 นาที)
            var expireSpan = (user.SessionTimeoutMinutes.HasValue && user.SessionTimeoutMinutes > 0)
                ? TimeSpan.FromMinutes(user.SessionTimeoutMinutes.Value)
                : (isSalesRep ? TimeSpan.FromMinutes(10) : TimeSpan.FromHours(12));

            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal,
                new AuthenticationProperties { IsPersistent = false, ExpiresUtc = DateTimeOffset.UtcNow.Add(expireSpan) });

            string resolvedArea = GeoLocationHelper.ReverseGeocode(lat, lng, locationName);
            if (!string.IsNullOrEmpty(accuracy) && accuracy != "0")
            {
                resolvedArea += $" (±{accuracy}ม.)";
            }

            string deviceSummary = AuditTrailHelper.GetDeviceSummary(HttpContext);
            string clientIp = GetRealIpAddress();
            AuditTrailHelper.CacheLoginGeo(_cache, user.Username, sessionToken, lat ?? "", lng ?? "", resolvedArea, deviceSummary);

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = user.Id,
                Username = user.Username,
                Action = "LOGIN",
                Detail = $"User {user.FullName} ({user.Position}) logged in | เวลาเข้า: {loginThai:dd/MM/yyyy HH:mm:ss} | อุปกรณ์: {deviceSummary}{(hadActiveSession ? " | [เข้าซ้อน: ตัดเซสชันเครื่องเดิม]" : "")}",
                Latitude = lat ?? "",
                Longitude = lng ?? "",
                Area = resolvedArea,
                IPAddress = clientIp,
                CreatedAt = loginUtc
            });

            if (hadActiveSession)
            {
                _db.AuditLogs.Add(new AuditLog
                {
                    UserId = user.Id,
                    Username = user.Username,
                    Action = "CONCURRENT_LOGIN_REPLACED",
                    Detail = $"เครื่องใหม่ ({deviceSummary}) เข้าระบบซ้อนและตัดเซสชันเครื่องเดิมอัตโนมัติ | เวลา: {loginThai:dd/MM/yyyy HH:mm:ss}",
                    Latitude = lat ?? "",
                    Longitude = lng ?? "",
                    Area = resolvedArea,
                    IPAddress = clientIp,
                    CreatedAt = loginUtc
                });
            }
            await _db.SaveChangesAsync();

            _cache.Remove($"must_change_pwd_{user.Username.ToLower()}");
            if (DebtStatusPermissionHelper.ShouldEnforcePasswordChange(user))
            {
                return RedirectToAction("ChangePassword", "Account");
            }

            _logger.LogInformation($"User {username} logged in.");
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) 
                && !returnUrl.Contains("AccessDenied", StringComparison.OrdinalIgnoreCase) 
                && !returnUrl.Contains("Login", StringComparison.OrdinalIgnoreCase)
                && !returnUrl.Equals("/Dashboard", StringComparison.OrdinalIgnoreCase)
                && !returnUrl.Equals("/", StringComparison.OrdinalIgnoreCase))
            {
                return Redirect(returnUrl);
            }

            var allowedPages = user.AllowedPages?.Split(',').Select(p => p.Trim().ToLower()) ?? Array.Empty<string>();
            if (user.Role == "admin" || allowedPages.Contains("dashboard"))
            {
                return RedirectToAction("Index", "Dashboard");
            }
            return RedirectToAction("Index", "SalesBill");
        }

        [HttpGet]
        [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
        public async Task<IActionResult> CheckSessionStatus()
        {
            if (User.Identity?.IsAuthenticated != true)
            {
                return Json(new { valid = false, reason = "unauthenticated" });
            }

            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var sessionTokenClaim = User.FindFirst("SessionToken")?.Value;

            if (string.IsNullOrEmpty(userIdStr) || string.IsNullOrEmpty(sessionTokenClaim) || !int.TryParse(userIdStr, out int userId))
            {
                return Json(new { valid = false, reason = "invalid_token" });
            }

            if (ConcurrentLoginHelper.IsAllowed(User.Identity?.Name))
            {
                return Json(new { valid = true });
            }

            var cacheKey = $"UserSession_{userId}";
            if (!_cache.TryGetValue(cacheKey, out string? validToken))
            {
                validToken = await _db.Users
                    .Where(u => u.Id == userId)
                    .Select(u => u.CurrentSessionToken)
                    .FirstOrDefaultAsync();

                if (!string.IsNullOrEmpty(validToken))
                {
                    _cache.Set(cacheKey, validToken, TimeSpan.FromMinutes(30));
                }
            }

            if (!string.IsNullOrEmpty(validToken) && !string.Equals(validToken, sessionTokenClaim, StringComparison.Ordinal))
            {
                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Json(new { valid = false, reason = "concurrent_login" });
            }

            return Json(new { valid = true });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var username = User.Identity?.Name ?? "Unknown";
            var userIdStr = User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            var sessionTokenClaim = User.FindFirst("SessionToken")?.Value;

            if (int.TryParse(userIdStr, out int userId) && !ConcurrentLoginHelper.IsAllowed(username))
            {
                var dbUser = await _db.Users.FindAsync(userId);
                // ล้าง CurrentSessionToken เฉพาะเมื่อตรงกับเซสชันนี้เท่านั้น (เพื่อไม่ให้ไปตัดเซสชันของเครื่องใหม่)
                if (dbUser != null && !string.IsNullOrEmpty(sessionTokenClaim) && dbUser.CurrentSessionToken == sessionTokenClaim)
                {
                    dbUser.CurrentSessionToken = "";
                    _cache.Remove($"UserSession_{userId}");
                }
            }

            await AuditTrailHelper.CloseLastMenuVisitAsync(_db, _cache, username, sessionTokenClaim);

            var lastLogin = await _db.AuditLogs
                .Where(a => a.Username == username && a.Action == "LOGIN")
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefaultAsync();
            int? duration = null;
            if (lastLogin != null)
            {
                var mins = (int)(DateTime.UtcNow - lastLogin.CreatedAt).TotalMinutes;
                if (mins >= 0 && mins <= 1440) duration = mins;
            }

            var logoutUtc = DateTime.UtcNow;
            var logoutThai = TimeHelper.ToThaiTime(logoutUtc);
            _db.AuditLogs.Add(new AuditLog
            {
                Username = username,
                Action = "LOGOUT",
                Detail = $"User {username} logged out manually | เวลาออก: {logoutThai:dd/MM/yyyy HH:mm:ss} | ใช้งานรวม: {duration ?? 0} นาที",
                DurationMinutes = duration,
                IPAddress = GetRealIpAddress(),
                CreatedAt = logoutUtc
            });
            await _db.SaveChangesAsync();
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction("Login");
        }

        [HttpGet]
        public async Task<IActionResult> SecurityLogout(string? reason)
        {
            var username = User.Identity?.Name ?? "Unknown";
            await AuditTrailHelper.CloseLastMenuVisitAsync(_db, _cache, username, User.FindFirst("SessionToken")?.Value);
            var lastLogin = await _db.AuditLogs
                .Where(a => a.Username == username && a.Action == "LOGIN")
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefaultAsync();
            int? duration = null;
            if (lastLogin != null)
            {
                var mins = (int)(DateTime.UtcNow - lastLogin.CreatedAt).TotalMinutes;
                if (mins >= 0 && mins <= 1440) duration = mins;
            }

            _db.AuditLogs.Add(new AuditLog
            {
                Username = username,
                Action = "SECURITY_VIOLATION_LOGOUT",
                Detail = $"Forced Security Logout for {username}: {reason ?? "CAPTURE_VIOLATION"}",
                DurationMinutes = duration,
                IPAddress = GetRealIpAddress(),
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            string blockedReason = reason == "IDLE_TIMEOUT_5_MINS" ? "idle" : "capture";
            return RedirectToAction("Login", new { blocked = blockedReason });
        }

        [HttpPost]
        public async Task<IActionResult> ForceLogout([FromBody] ForceLogoutRequest req)
        {
            var username = User.Identity?.Name ?? "Unknown";
            await AuditTrailHelper.CloseLastMenuVisitAsync(_db, _cache, username, User.FindFirst("SessionToken")?.Value);
            var lastLogin = await _db.AuditLogs
                .Where(a => a.Username == username && a.Action == "LOGIN")
                .OrderByDescending(a => a.CreatedAt)
                .FirstOrDefaultAsync();
            int? duration = null;
            if (lastLogin != null)
            {
                var mins = (int)(DateTime.UtcNow - lastLogin.CreatedAt).TotalMinutes;
                if (mins >= 0 && mins <= 1440) duration = mins;
            }

            _db.AuditLogs.Add(new AuditLog
            {
                Username = username,
                Action = "SECURITY_VIOLATION_LOGOUT",
                Detail = $"System forced logout for {username}: {req?.Reason ?? "TIMEOUT"}",
                DurationMinutes = duration,
                Latitude = req?.Lat ?? "",
                Longitude = req?.Lng ?? "",
                Area = GeoLocationHelper.ReverseGeocode(req?.Lat, req?.Lng),
                IPAddress = GetRealIpAddress(),
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            Response.Cookies.Delete(".AspNetCore.Cookies");
            return Json(new { success = true });
        }

        private async Task<bool> CanManageUsersAsync()
        {
            var username = User.Identity?.Name ?? "";
            if (User.IsInRole("admin") || User.IsInRole("Admin") 
                || username.Equals("admin", StringComparison.OrdinalIgnoreCase)
                || username.Equals("ART", StringComparison.OrdinalIgnoreCase))
                return true;

            var roleClaim = (User.FindFirst(ClaimTypes.Role)?.Value ?? User.FindFirst("Role")?.Value ?? "").ToLower();
            if (roleClaim == "admin" || roleClaim == "administrator")
                return true;

            var allowedPagesClaim = User.FindFirst("AllowedPages")?.Value ?? "";
            if (allowedPagesClaim.Split(',', StringSplitOptions.RemoveEmptyEntries)
                                 .Any(p => p.Trim().Equals("Users", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(username))
            {
                var dbUser = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => EF.Functions.ILike(u.Username, username));
                if (dbUser != null)
                {
                    if (dbUser.Role?.Trim().ToLower() == "admin" || dbUser.Username.ToLower() == "admin" || dbUser.Username.ToLower() == "art")
                        return true;

                    var pages = (dbUser.AllowedPages ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
                    if (pages.Any(p => p.Trim().Equals("Users", StringComparison.OrdinalIgnoreCase)))
                        return true;
                }
            }

            return false;
        }

        [Authorize, HttpGet]
        public async Task<IActionResult> Users(string? search, string? position, string? role, string? region, string? status, string? permission)
        {
            if (!await CanManageUsersAsync())
            {
                TempData["Error"] = "คุณไม่มีสิทธิ์เข้าใช้งานหน้าจัดการผู้ใช้ (ต้องเป็นผู้ดูแลระบบ หรือได้รับสิทธิ์ 'จัดการผู้ใช้')";
                return RedirectToAction("Index", "Home");
            }

            var q = _db.Users.AsNoTracking().AsQueryable();
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim();
                q = q.Where(u => (u.Username != null && u.Username.Contains(s)) || 
                                 (u.FullName != null && u.FullName.Contains(s)) || 
                                 (u.Position != null && u.Position.Contains(s)) ||
                                 (u.SalesRepCode != null && u.SalesRepCode.Contains(s)));
            }

            if (!string.IsNullOrWhiteSpace(position))
            {
                var pos = position.Trim();
                q = q.Where(u => u.Position != null && u.Position.Contains(pos));
            }

            if (!string.IsNullOrWhiteSpace(role))
            {
                var r = role.Trim().ToLower();
                q = q.Where(u => u.Role != null && u.Role.ToLower() == r);
            }

            if (!string.IsNullOrWhiteSpace(region))
            {
                var reg = region.Trim();
                q = q.Where(u => (u.AllowedRegion != null && u.AllowedRegion.Contains(reg)) || (u.AllowedProvinces != null && u.AllowedProvinces.Contains(reg)));
            }

            if (!string.IsNullOrWhiteSpace(status))
            {
                if (status == "active") q = q.Where(u => u.IsActive);
                else if (status == "inactive") q = q.Where(u => !u.IsActive);
            }

            if (!string.IsNullOrWhiteSpace(permission))
            {
                if (permission == "restore") q = q.Where(u => u.CanRestoreCancelledBill || u.Role == "admin");
                else if (permission == "cancel_view") q = q.Where(u => u.Role == "admin" || (u.AllowedPages != null && u.AllowedPages.Contains("Cancelled")));
                else if (permission == "salesrep") q = q.Where(u => u.Position != null && (u.Position.Contains("ผู้แทน") || u.Position.Contains("พนักงานขาย")));
                else if (permission == "creditnote") q = q.Where(u => u.Role == "admin" || (u.AllowedPages != null && u.AllowedPages.Contains("CreditNote")));

                else if (permission == "returned_to_account") q = q.Where(u => u.Role == "admin" || u.CanManageReturnedBills || (u.Position != null && (u.Position.Contains("หัวหน้า") || u.Position.Contains("ผู้บริหาร"))) || (u.Username == "nid") || (u.FullName != null && u.FullName.Contains("วนิดา")) || (u.AllowedPages != null && u.AllowedPages.Contains("ReturnedToAccount")));
            }

            var allPositions = await _db.Users.AsNoTracking()
                .Select(u => u.Position)
                .Where(p => !string.IsNullOrEmpty(p))
                .Distinct()
                .OrderBy(p => p)
                .ToListAsync();

            var allRegions = RegionHelper.GetRegions();

            ViewBag.Search = search;
            ViewBag.Position = position;
            ViewBag.Role = role;
            ViewBag.Region = region;
            ViewBag.Status = status;
            ViewBag.Permission = permission;
            ViewBag.AllPositions = allPositions;
            ViewBag.AllRegions = allRegions;
            ViewBag.CanViewPasswords = DebtStatusPermissionHelper.CanViewUserPasswords(User);

            var userList = await q.OrderBy(u => u.Username).ToListAsync();
            return View(userList);
        }

        private async Task LoadLocationDataAsync()
        {
            ViewBag.Regions = RegionHelper.GetRegions();
            ViewBag.Provinces = RegionHelper.DisplayProvinces;
            ViewBag.AllThailandProvinces = RegionHelper.GetAllProvinces();

            try
            {
                ViewBag.ProvinceDistricts = ThailandDistrictData.All;
                ViewBag.DbSalesReps = await SalesRepHelper.GetAllKnownSalesRepsAsync(_db, _cache);
            }
            catch
            {
                ViewBag.ProvinceDistricts = ThailandDistrictData.All;
                ViewBag.DbSalesReps = new List<string>();
            }
        }

        [Authorize, HttpGet]
        public async Task<IActionResult> CreateUser()
        {
            if (!await CanManageUsersAsync())
            {
                TempData["Error"] = "คุณไม่มีสิทธิ์สร้างหรือแก้ไขผู้ใช้";
                return RedirectToAction("Index", "Home");
            }
            await LoadLocationDataAsync();
            return View(new AppUser());
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateUser(string username, string fullName, string password,
            string role, string position, string? salesRepCode, int? sessionTimeoutMinutes, 
            string? allowedRegion, string? allowedProvinces, string? allowedDistricts, 
            string[]? pages, bool canViewPaymentDetails, bool canChangeDebtStatus, bool canChangePaidBillStatus, bool canCancelBill, bool canRestoreCancelledBill, bool canManageReturnedBills, bool canDeleteSalesBill, bool canDeleteDebtor, 
            bool canDownload, bool canScreenCapture)
        {
            if (!await CanManageUsersAsync())
            {
                TempData["Error"] = "คุณไม่มีสิทธิ์สร้างหรือแก้ไขผู้ใช้";
                return RedirectToAction("Index", "Home");
            }
            var cleanUsername = SanitizeUsername(username);
            var cleanPassword = (password ?? "").Trim();
            var cleanFullName = (fullName ?? "").Trim();
            var cleanSalesRepCode = (salesRepCode ?? "").Trim();

            if (string.IsNullOrEmpty(cleanUsername) || string.IsNullOrEmpty(cleanPassword))
            {
                TempData["Error"] = "กรุณากรอกชื่อผู้ใช้และรหัสผ่าน";
                return RedirectToAction("CreateUser");
            }

            if (_db.Users.Any(u => EF.Functions.ILike(u.Username, cleanUsername)))
            {
                TempData["Error"] = $"ชื่อผู้ใช้ '{cleanUsername}' นี้ถูกใช้งานแล้ว";
                return RedirectToAction("CreateUser");
            }

            bool isTargetSalesRep = (position == "ผู้แทนขาย" || (position != null && (position.Contains("ผู้แทน") || position.Contains("พนักงานขาย")))) && role != "admin";
            if (isTargetSalesRep)
            {
                canRestoreCancelledBill = false;
                if (pages != null)
                {
                    pages = pages.Where(p => !p.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) && !p.Equals("DebtorCancelled", StringComparison.OrdinalIgnoreCase)).ToArray();
                }
            }

            var allowedPagesStr = pages != null && pages.Length > 0 ? string.Join(",", pages) : "";

            _db.Users.Add(new AppUser
            {
                Username = cleanUsername,
                FullName = cleanFullName,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(cleanPassword),
                PlainPassword = cleanPassword,
                Role = role,
                Position = position ?? "ผู้แทนขาย",
                SalesRepCode = cleanSalesRepCode,
                SessionTimeoutMinutes = (sessionTimeoutMinutes == null || sessionTimeoutMinutes == 0) ? null : sessionTimeoutMinutes,
                AllowedRegion = (allowedRegion ?? "").Trim(),
                AllowedProvinces = (allowedProvinces ?? "").Trim(),
                AllowedDistricts = (allowedDistricts ?? "").Trim(),
                AllowedPages = allowedPagesStr,
                CanViewPaymentDetails = canViewPaymentDetails,
                CanChangeDebtStatus = canChangeDebtStatus,
                CanChangePaidBillStatus = canChangePaidBillStatus,
                CanCancelBill = canCancelBill,
                CanRestoreCancelledBill = canRestoreCancelledBill,
                CanManageReturnedBills = canManageReturnedBills,
                CanDeleteSalesBill = canDeleteSalesBill,
                CanDeleteDebtor = canDeleteDebtor,
                CanDownload = canDownload,
                CanScreenCapture = canScreenCapture,
                CurrentSessionToken = "",
                IsActive = true,
                CreatedAt = DateTime.Now
            });
            _db.AuditLogs.Add(new AuditLog
            {
                Username = User.Identity?.Name ?? "",
                Action = "CREATE_USER",
                Detail = $"Created user: {cleanUsername} ({position}) role={role} timeout={sessionTimeoutMinutes} pages={allowedPagesStr}",
                IPAddress = GetRealIpAddress(),
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();
            TempData["Success"] = $"สร้างบัญชีผู้ใช้ '{cleanUsername}' สำเร็จ";
            return RedirectToAction("Users");
        }

        [Authorize, HttpGet]
        public async Task<IActionResult> EditUser(int id)
        {
            if (!await CanManageUsersAsync())
            {
                TempData["Error"] = "คุณไม่มีสิทธิ์สร้างหรือแก้ไขผู้ใช้";
                return RedirectToAction("Index", "Home");
            }
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();
            ViewBag.CanViewPasswords = DebtStatusPermissionHelper.CanViewUserPasswords(User);
            await LoadLocationDataAsync();
            return View(user);
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> EditUser(int id, string fullName, string role, string position,
            string? salesRepCode, int? sessionTimeoutMinutes, bool isActive, string? newPassword,
            string? allowedRegion, string? allowedProvinces, string? allowedDistricts, 
            string[]? pages, bool canViewPaymentDetails, bool canChangeDebtStatus, bool canChangePaidBillStatus, bool canCancelBill, bool canRestoreCancelledBill, bool canManageReturnedBills, bool canDeleteSalesBill, bool canDeleteDebtor, 
            bool canDownload, bool canScreenCapture)
        {
            if (!await CanManageUsersAsync())
            {
                TempData["Error"] = "คุณไม่มีสิทธิ์สร้างหรือแก้ไขผู้ใช้";
                return RedirectToAction("Index", "Home");
            }
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();
            user.FullName = (fullName ?? "").Trim();
            user.Role = role;
            user.Position = position ?? "ผู้แทนขาย";
            user.SalesRepCode = (salesRepCode ?? "").Trim();
            user.SessionTimeoutMinutes = (sessionTimeoutMinutes == null || sessionTimeoutMinutes == 0) ? null : sessionTimeoutMinutes;
            user.IsActive = isActive;
            user.AllowedRegion = (allowedRegion ?? "").Trim();
            user.AllowedProvinces = (allowedProvinces ?? "").Trim();
            user.AllowedDistricts = (allowedDistricts ?? "").Trim();
            bool isTargetSalesRep = (position == "ผู้แทนขาย" || (position != null && (position.Contains("ผู้แทน") || position.Contains("พนักงานขาย")))) && role != "admin";
            if (isTargetSalesRep)
            {
                canRestoreCancelledBill = false;
                if (pages != null)
                {
                    pages = pages.Where(p => !p.Equals("Cancelled", StringComparison.OrdinalIgnoreCase) && !p.Equals("DebtorCancelled", StringComparison.OrdinalIgnoreCase)).ToArray();
                }
            }

            user.AllowedPages = pages != null && pages.Length > 0 ? string.Join(",", pages) : "";
            user.CanViewPaymentDetails = canViewPaymentDetails;
            user.CanChangeDebtStatus = canChangeDebtStatus;
            user.CanChangePaidBillStatus = canChangePaidBillStatus;
            user.CanCancelBill = canCancelBill;
            user.CanRestoreCancelledBill = canRestoreCancelledBill;
            user.CanManageReturnedBills = canManageReturnedBills;
            user.CanDeleteSalesBill = canDeleteSalesBill;
            user.CanDeleteDebtor = canDeleteDebtor;
            user.CanDownload = canDownload;
            user.CanScreenCapture = canScreenCapture;

            if (!string.IsNullOrWhiteSpace(newPassword))
            {
                var trimmedPwd = newPassword.Trim();
                user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(trimmedPwd);
                user.PlainPassword = trimmedPwd;
                user.CurrentSessionToken = "";
                _cache.Remove($"UserSession_{user.Id}");
            }
            if (!isActive)
            {
                user.CurrentSessionToken = "";
                _cache.Remove($"UserSession_{user.Id}");
            }

            _db.AuditLogs.Add(new AuditLog
            {
                Username = User.Identity?.Name ?? "",
                Action = "EDIT_USER",
                Detail = $"Edited user id={id} role={role} pos={position} pages={user.AllowedPages}",
                IPAddress = GetRealIpAddress(),
                CreatedAt = DateTime.UtcNow
            });
            await _db.SaveChangesAsync();
            _cache.Remove($"user_perm_{user.Username}");
            TempData["Success"] = $"แก้ไขข้อมูลและสิทธิ์ผู้ใช้ '{user.Username}' สำเร็จ";
            return RedirectToAction("Users");
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPassword(int id, string? newPassword)
        {
            if (!await CanManageUsersAsync())
            {
                TempData["Error"] = "คุณไม่มีสิทธิ์รีเซ็ตรหัสผ่าน";
                return RedirectToAction("Index", "Home");
            }
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();

            if (string.IsNullOrWhiteSpace(newPassword))
            {
                TempData["Error"] = "กรุณากรอกรหัสผ่านใหม่ที่ต้องการกำหนด";
                return RedirectToAction("Users");
            }

            var passwordToSet = newPassword.Trim();
            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(passwordToSet);
            user.PlainPassword = passwordToSet;

            _db.AuditLogs.Add(new AuditLog
            {
                Username = User.Identity?.Name ?? "",
                Action = "RESET_PASSWORD",
                Detail = $"Admin reset password for user '{user.Username}' ({user.FullName})",
                IPAddress = GetRealIpAddress(),
                CreatedAt = DateTime.UtcNow
            });

            await _db.SaveChangesAsync();
            TempData["Success"] = $"รีเซ็ตรหัสผ่านของผู้ใช้ '{user.Username}' ({user.FullName}) สำเร็จแล้ว (รหัสผ่านใหม่: {passwordToSet})";
            return RedirectToAction("Users");
        }

        [Authorize, HttpPost, ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int id)
        {
            if (!await CanManageUsersAsync())
            {
                TempData["Error"] = "คุณไม่มีสิทธิ์ลบผู้ใช้";
                return RedirectToAction("Index", "Home");
            }
            var user = await _db.Users.FindAsync(id);
            if (user == null) return NotFound();
            if (user.Username == "admin")
            {
                TempData["Error"] = "ไม่สามารถลบบัญชี admin หลักได้";
                return RedirectToAction("Users");
            }

            _db.AuditLogs.Add(new AuditLog
            {
                Username = User.Identity?.Name ?? "",
                Action = "DELETE_USER",
                Detail = $"Deleted user: {user.Username} (Role: {user.Role}, Position: {user.Position})",
                IPAddress = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "",
                CreatedAt = DateTime.UtcNow
            });

            _db.Users.Remove(user);
            await _db.SaveChangesAsync();
            TempData["Success"] = $"ลบบัญชีผู้ใช้ '{user.Username}' เรียบร้อยแล้ว";
            return RedirectToAction("Users");
        }

        public IActionResult AccessDenied()
        {
            var allowedPages = User.FindFirst("AllowedPages")?.Value?.Split(',').Select(p => p.Trim().ToLower()) ?? Array.Empty<string>();
            if (User.IsInRole("admin") || allowedPages.Contains("dashboard")) return RedirectToAction("Index", "Dashboard");
            return RedirectToAction("Index", "SalesBill");
        }

        private string GetRealIpAddress()
        {
            var xff = HttpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault();
            if (!string.IsNullOrEmpty(xff))
            {
                var ips = xff.Split(',', StringSplitOptions.RemoveEmptyEntries);
                if (ips.Length > 0)
                    return ips[0].Trim();
            }
            var cfIp = HttpContext.Request.Headers["CF-Connecting-IP"].FirstOrDefault();
            if (!string.IsNullOrEmpty(cfIp)) return cfIp.Trim();

            var xRealIp = HttpContext.Request.Headers["X-Real-IP"].FirstOrDefault();
            if (!string.IsNullOrEmpty(xRealIp)) return xRealIp.Trim();

            return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "Unknown";
        }
        [HttpPost, Authorize]
        public async Task<IActionResult> VerifyApproverPassword([FromForm] string password, [FromForm] string? targetType = null)
        {
            bool isReturnedOrCancel = string.Equals(targetType, "returned", StringComparison.OrdinalIgnoreCase) || 
                                     string.Equals(targetType, "cancel", StringComparison.OrdinalIgnoreCase);
            var (isValid, approverName) = isReturnedOrCancel
                ? await DebtStatusPermissionHelper.VerifyReturnedBillApproverPasswordAsync(_db, password)
                : await DebtStatusPermissionHelper.VerifyPaidBillApproverPasswordAsync(_db, password);

            if (isValid)
            {
                return Json(new { success = true, approver = approverName });
            }

            string errMsg = "รหัสผ่านไม่ถูกต้อง หรือท่านไม่มีสิทธิ์ในการดำเนินการนี้";

            return Json(new { success = false, message = errMsg });
        }

        [HttpGet, Authorize]
        public async Task<IActionResult> ChangePassword()
        {
            var username = User.Identity?.Name ?? "";
            var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Username.ToLower() == username.ToLower());
            if (user == null) return RedirectToAction("Login");

            ViewBag.IsForced = DebtStatusPermissionHelper.ShouldEnforcePasswordChange(user);
            ViewBag.FullName = user.FullName;
            ViewBag.Username = user.Username;
            return View();
        }

        [HttpPost, Authorize, ValidateAntiForgeryToken]
        public async Task<IActionResult> ChangePassword(string? oldPassword, string? newPassword, string? confirmPassword)
        {
            var username = User.Identity?.Name ?? "";
            var user = await _db.Users.FirstOrDefaultAsync(u => u.Username.ToLower() == username.ToLower());
            if (user == null) return RedirectToAction("Login");

            ViewBag.IsForced = DebtStatusPermissionHelper.ShouldEnforcePasswordChange(user);
            ViewBag.FullName = user.FullName;
            ViewBag.Username = user.Username;

            if (string.IsNullOrEmpty(oldPassword) || string.IsNullOrEmpty(newPassword) || string.IsNullOrEmpty(confirmPassword))
            {
                ViewBag.Error = "กรุณากรอกข้อมูลให้ครบทุกช่อง";
                return View();
            }

            if (!BCrypt.Net.BCrypt.Verify(oldPassword, user.PasswordHash))
            {
                ViewBag.Error = "รหัสผ่านเดิมไม่ถูกต้อง";
                return View();
            }

            if (newPassword != confirmPassword)
            {
                ViewBag.Error = "รหัสผ่านใหม่และยืนยันรหัสผ่านใหม่ไม่ตรงกัน";
                return View();
            }

            if (newPassword.Any(char.IsWhiteSpace))
            {
                ViewBag.Error = "รหัสผ่านใหม่ต้องไม่มีช่องว่าง";
                return View();
            }

            bool hasLength = newPassword.Length >= 8;
            bool hasUpper = System.Text.RegularExpressions.Regex.IsMatch(newPassword, "[A-Z]");
            bool hasLower = System.Text.RegularExpressions.Regex.IsMatch(newPassword, "[a-z]");
            bool hasDigit = System.Text.RegularExpressions.Regex.IsMatch(newPassword, "[0-9]");
            bool hasSpecial = System.Text.RegularExpressions.Regex.IsMatch(newPassword, "[^a-zA-Z0-9\\s]");

            if (!hasLength || !hasUpper || !hasLower || !hasDigit || !hasSpecial)
            {
                ViewBag.Error = "รหัสผ่านใหม่ยังไม่ตรงตามเงื่อนไขความปลอดภัย (อย่างน้อย 8 ตัวอักษร, มีพิมพ์ใหญ่ A-Z, พิมพ์เล็ก a-z, ตัวเลข 0-9 และอักขระพิเศษ)";
                return View();
            }

            if (BCrypt.Net.BCrypt.Verify(newPassword, user.PasswordHash))
            {
                ViewBag.Error = "รหัสผ่านใหม่ต้องไม่ซ้ำกับรหัสผ่านเดิม";
                return View();
            }

            user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
            user.PlainPassword = newPassword;
            user.MustChangePassword = false;
            user.PasswordChangedAt = DateTime.UtcNow;

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = user.Id,
                Username = user.Username,
                Action = "CHANGE_PASSWORD",
                Detail = $"User '{user.Username}' ({user.FullName}) changed their password",
                IPAddress = GetRealIpAddress(),
                CreatedAt = DateTime.UtcNow
            });

            await _db.SaveChangesAsync();
            _cache.Remove($"must_change_pwd_{user.Username.ToLower()}");

            TempData["Success"] = "เปลี่ยนรหัสผ่านสำเร็จแล้ว สามารถเข้าใช้งานระบบได้ตามปกติ";
            var allowedPages = (user.AllowedPages ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim().ToLower());
            if (user.Role == "admin" || allowedPages.Contains("dashboard"))
                return RedirectToAction("Index", "Dashboard");
            return RedirectToAction("Index", "SalesBill");
        }

        [HttpGet, AllowAnonymous]
        public IActionResult Ping() => Ok(new { ok = true, t = DateTime.Now });
    }

    public class ForceLogoutRequest
    {
        public string? Reason { get; set; }
        public string? Lat { get; set; }
        public string? Lng { get; set; }
    }
}