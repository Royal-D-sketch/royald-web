using System;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using RoyalD.Web.Models;

namespace RoyalD.Web.Services
{
    public static class DebtStatusPermissionHelper
    {
        public const string MasterPasswordBackup = "029030445Rd*";
        public const string MasterPasswordOld = "029030445";

        /// <summary>
        /// ตรวจสอบสิทธิ์เปลี่ยนสถานะหนี้รายการอื่นๆ ที่ไม่ใช่สถานะครบแล้ว (บิลค้างชำระทั่วไป: ผ่อนชำระ, เลื่อนนัด, รอสินค้า, จัดส่ง, เปลี่ยนสินค้า, รับคืน, ฝากขาย, หนี้สูญ)
        /// ผู้มีสิทธิ์: ผู้ที่ได้รับสิทธิ์ CanChangeDebtStatus, admin, หรือกลุ่มผู้บริหาร/หัวหน้า/คุณธัญชนก/คุณกุลยา
        /// </summary>
        public static bool CanChangeDebtStatus(AppUser? user, ClaimsPrincipal? principal = null)
        {
            if (user == null && principal == null) return false;

            if (user?.CanChangeDebtStatus == true)
                return true;

            var claimChange = principal?.FindFirst("CanChangeDebtStatus")?.Value;
            if (claimChange != null && claimChange.Equals("true", StringComparison.OrdinalIgnoreCase))
                return true;

            string username = (user?.Username ?? principal?.Identity?.Name ?? "").Trim();
            string fullName = (user?.FullName ?? principal?.FindFirst("FullName")?.Value ?? "").Trim();
            string position = (user?.Position ?? principal?.FindFirst("Position")?.Value ?? "").Trim();
            string role = (user?.Role ?? principal?.FindFirst(ClaimTypes.Role)?.Value ?? principal?.FindFirst("Role")?.Value ?? "").Trim().ToLower();

            // 1. admin (Role "admin" รวมถึง Username "admin", "ART", คุณปภาวดี อินจันทร์)
            if (role == "admin" || role == "administrator" || 
                username.Equals("admin", StringComparison.OrdinalIgnoreCase) || 
                username.Equals("ART", StringComparison.OrdinalIgnoreCase) || 
                fullName.Contains("ปภาวดี"))
                return true;

            // 2. คุณธัญชนก
            if (fullName.Contains("ธัญชนก"))
                return true;

            // 3. คุณกุลยา
            if (username.Equals("Kullaya", StringComparison.OrdinalIgnoreCase) || fullName.Contains("กุลยา"))
                return true;

            // 4. หัวหน้า (Position มีคำว่า "หัวหน้า" เช่น หัวหน้างาน, หัวหน้าแผนก)
            if (position.Contains("หัวหน้า"))
                return true;

            // 5. ผู้บริหาร (Position มีคำว่า "ผู้บริหาร")
            if (position.Contains("ผู้บริหาร"))
                return true;

            return false;
        }

        /// <summary>
        /// ตรวจสอบสิทธิ์เปลี่ยนสถานะบิลที่ชำระเงินครบแล้ว (Fully Paid Bills)
        /// ผู้มีสิทธิ์: คุณธัญชนก, คุณกุลยา, admin, หัวหน้า, ผู้บริหาร หรือได้รับสิทธิ์ CanChangePaidBillStatus
        /// หมายเหตุ: ผู้ใช้อื่นที่ไม่มีสิทธิ์ต้องไม่มีสิทธิ์กดเด็ดขาด
        /// </summary>
        public static bool CanChangePaidBillStatus(AppUser? user, ClaimsPrincipal? principal = null)
        {
            if (user == null && principal == null) return false;

            if (user?.CanChangePaidBillStatus == true)
                return true;

            var claimPaid = principal?.FindFirst("CanChangePaidBillStatus")?.Value;
            if (claimPaid != null && claimPaid.Equals("true", StringComparison.OrdinalIgnoreCase))
                return true;

            string username = (user?.Username ?? principal?.Identity?.Name ?? "").Trim();
            string fullName = (user?.FullName ?? principal?.FindFirst("FullName")?.Value ?? "").Trim();
            string position = (user?.Position ?? principal?.FindFirst("Position")?.Value ?? "").Trim();
            string role = (user?.Role ?? principal?.FindFirst(ClaimTypes.Role)?.Value ?? principal?.FindFirst("Role")?.Value ?? "").Trim().ToLower();

            // 1. admin (Role "admin" รวมถึง Username "admin", "ART", คุณปภาวดี อินจันทร์)
            if (role == "admin" || role == "administrator" || 
                username.Equals("admin", StringComparison.OrdinalIgnoreCase) || 
                username.Equals("ART", StringComparison.OrdinalIgnoreCase) || 
                fullName.Contains("ปภาวดี"))
                return true;

            // 2. คุณธัญชนก
            if (fullName.Contains("ธัญชนก"))
                return true;

            // 3. คุณกุลยา
            if (username.Equals("Kullaya", StringComparison.OrdinalIgnoreCase) || fullName.Contains("กุลยา"))
                return true;

            // 4. หัวหน้า (Position มีคำว่า "หัวหน้า" เช่น หัวหน้างาน, หัวหน้าแผนก)
            if (position.Contains("หัวหน้า"))
                return true;

            // 5. ผู้บริหาร (Position มีคำว่า "ผู้บริหาร")
            if (position.Contains("ผู้บริหาร"))
                return true;

            return false;
        }

        /// <summary>
        /// ตรวจสอบสิทธิ์เปลี่ยนสถานะบิลจากค้างปกติเป็นบิลส่งกลับบัญชี (ReturnedToAccount) และบิลส่งไปจัดส่ง (ReturnToDelivery)
        /// ผู้มีสิทธิ์: คุณธัญชนก, คุณกุลยา, admin, หัวหน้า, ผู้บริหาร, คุณวนิดา หรือได้รับสิทธิ์ CanManageReturnedBills
        /// หมายเหตุ: คุณปภาวดี อินจันทร์ (ART) ตำแหน่งพนักงาน มีสิทธิ์ผ่านบทบาท admin
        /// </summary>
        public static bool CanManageReturnedBills(AppUser? user, ClaimsPrincipal? principal = null)
        {
            if (user == null && principal == null) return false;

            if (user?.CanManageReturnedBills == true)
                return true;

            var claimCanManage = principal?.FindFirst("CanManageReturnedBills")?.Value;
            if (claimCanManage != null && claimCanManage.Equals("true", StringComparison.OrdinalIgnoreCase))
                return true;

            string username = (user?.Username ?? principal?.Identity?.Name ?? "").Trim();
            string fullName = (user?.FullName ?? principal?.FindFirst("FullName")?.Value ?? "").Trim();
            string position = (user?.Position ?? principal?.FindFirst("Position")?.Value ?? "").Trim();
            string role = (user?.Role ?? principal?.FindFirst(ClaimTypes.Role)?.Value ?? principal?.FindFirst("Role")?.Value ?? "").Trim().ToLower();

            // 1. admin (Role "admin" รวมถึง Username "admin", "ART", คุณปภาวดี อินจันทร์)
            if (role == "admin" || role == "administrator" || 
                username.Equals("admin", StringComparison.OrdinalIgnoreCase) || 
                username.Equals("ART", StringComparison.OrdinalIgnoreCase) || 
                fullName.Contains("ปภาวดี"))
                return true;

            // 2. คุณธัญชนก
            if (fullName.Contains("ธัญชนก"))
                return true;

            // 3. คุณกุลยา
            if (username.Equals("Kullaya", StringComparison.OrdinalIgnoreCase) || fullName.Contains("กุลยา"))
                return true;

            // 4. หัวหน้า (Position มีคำว่า "หัวหน้า")
            if (position.Contains("หัวหน้า"))
                return true;

            // 5. ผู้บริหาร (Position มีคำว่า "ผู้บริหาร")
            if (position.Contains("ผู้บริหาร"))
                return true;

            // 6. คุณวนิดา (Username "nid" หรือ ชื่อมีคำว่า "วนิดา")
            if (username.Equals("nid", StringComparison.OrdinalIgnoreCase) || fullName.Contains("วนิดา"))
                return true;

            return false;
        }

        /// <summary>
        /// ตรวจสอบสิทธิ์เปลี่ยนสถานะเป็น "บิลยกเลิก" (Cancelled)
        /// ผู้มีสิทธิ์: คุณธัญชนก, คุณกุลยา, admin, หัวหน้า, ผู้บริหาร, คุณวนิดา หรือได้รับสิทธิ์ CanCancelBill
        /// </summary>
        public static bool CanCancelBill(AppUser? user, ClaimsPrincipal? principal = null)
        {
            if (user == null && principal == null) return false;

            if (user?.CanCancelBill == true)
                return true;

            var claimCancel = principal?.FindFirst("CanCancelBill")?.Value;
            if (claimCancel != null && claimCancel.Equals("true", StringComparison.OrdinalIgnoreCase))
                return true;

            // ใช้สิทธิ์กลุ่มเดียวกับบิลส่งคืน (6 กลุ่ม)
            return CanManageReturnedBills(user, principal);
        }

        /// <summary>
        /// สำหรับความเข้ากันได้กับโค้ดเดิม
        /// </summary>
        public static bool CanCancelDebtStatus(AppUser? user, ClaimsPrincipal? principal = null)
        {
            return CanCancelBill(user, principal);
        }

        /// <summary>
        /// ตรวจสอบสิทธิ์กู้คืนจากบิลยกเลิกกลับเป็นบิลค้างชำระปกติ
        /// ผู้มีสิทธิ์: คุณธัญชนก, คุณกุลยา, admin, หัวหน้า, ผู้บริหาร หรือได้รับสิทธิ์ CanChangePaidBillStatus (คุณวนิดา ไม่มีสิทธิ์)
        /// </summary>
        public static bool CanRestoreCancelledBill(AppUser? user, ClaimsPrincipal? principal = null)
        {
            if (user == null && principal == null) return false;

            string username = (user?.Username ?? principal?.Identity?.Name ?? "").Trim();
            string fullName = (user?.FullName ?? principal?.FindFirst("FullName")?.Value ?? "").Trim();
            string position = (user?.Position ?? principal?.FindFirst("Position")?.Value ?? "").Trim();
            string role = (user?.Role ?? principal?.FindFirst(ClaimTypes.Role)?.Value ?? principal?.FindFirst("Role")?.Value ?? "").Trim().ToLower();

            bool isMasterAdmin = role == "admin" || role == "administrator" || 
                username.Equals("admin", StringComparison.OrdinalIgnoreCase) || 
                username.Equals("ART", StringComparison.OrdinalIgnoreCase) || 
                fullName.Contains("ปภาวดี");

            if (isMasterAdmin) return true;

            // ผู้แทนขายไม่มีสิทธิ์กู้คืนบิลยกเลิกโดยเด็ดขาด
            bool isSalesRep = position == "ผู้แทนขาย" || position.Contains("ผู้แทน") || position.Contains("พนักงานขาย");
            if (isSalesRep) return false;

            // 1. ตรวจสอบสิทธิ์โดยตรงจากช่อง CanRestoreCancelledBill
            if (user?.CanRestoreCancelledBill == true)
                return true;

            var claimRestore = principal?.FindFirst("CanRestoreCancelledBill")?.Value;
            if (claimRestore != null && claimRestore.Equals("true", StringComparison.OrdinalIgnoreCase))
                return true;

            // 2. สิทธิ์ระดับ CanChangePaidBillStatus
            if (user?.CanChangePaidBillStatus == true)
                return true;

            var claimPaid = principal?.FindFirst("CanChangePaidBillStatus")?.Value;
            if (claimPaid != null && claimPaid.Equals("true", StringComparison.OrdinalIgnoreCase))
                return true;

            // 4. คุณธัญชนก
            if (fullName.Contains("ธัญชนก"))
                return true;

            // 5. คุณกุลยา
            if (username.Equals("Kullaya", StringComparison.OrdinalIgnoreCase) || fullName.Contains("กุลยา"))
                return true;

            // 6. หัวหน้า (Position มีคำว่า "หัวหน้า")
            if (position.Contains("หัวหน้า"))
                return true;

            // 7. ผู้บริหาร (Position มีคำว่า "ผู้บริหาร")
            if (position.Contains("ผู้บริหาร"))
                return true;

            return false;
        }

        /// <summary>
        /// ตรวจสอบสิทธิ์เข้าใช้งานหน้าสรุปคำสั่งซื้อ:
        /// แอดมินเข้าได้เสมอ ส่วนผู้ใช้อื่นต้องมีสิทธิ์ "OrderSummary" ใน AllowedPages
        /// </summary>
        public static bool CanAccessOrderSummaryMt(System.Security.Claims.ClaimsPrincipal? user)
        {
            if (user?.Identity?.IsAuthenticated != true) return false;
            var username = (user.Identity?.Name ?? "").Trim();
            var role = user.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
            if (user.IsInRole("admin") || user.IsInRole("Admin")
                || role.Equals("admin", StringComparison.OrdinalIgnoreCase)
                || username.Equals("admin", StringComparison.OrdinalIgnoreCase)
                || username.Equals("ART", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            var allowedPages = user.FindFirst("AllowedPages")?.Value ?? "";
            return allowedPages
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Any(p => p.Trim().Equals("OrderSummary", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// สิทธิ์ดูรหัสผ่านในหน้าจัดการผู้ใช้งาน: เฉพาะ admin, ART, คุณปภาวดี, คุณธัญชนก, คุณกุลยา (Kullaya)
        /// </summary>
        public static bool CanViewUserPasswords(System.Security.Claims.ClaimsPrincipal? principal)
        {
            if (principal?.Identity?.IsAuthenticated != true) return false;
            var username = principal.Identity?.Name ?? "";
            var role = principal.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "";
            var fullName = principal.FindFirst("FullName")?.Value ?? "";

            if (role.Equals("admin", StringComparison.OrdinalIgnoreCase)
                || username.Equals("admin", StringComparison.OrdinalIgnoreCase)
                || username.Equals("ART", StringComparison.OrdinalIgnoreCase)
                || fullName.Contains("ปภาวดี"))
                return true;

            if (fullName.Contains("ธัญชนก"))
                return true;

            if (username.Equals("Kullaya", StringComparison.OrdinalIgnoreCase) || fullName.Contains("กุลยา"))
                return true;

            return false;
        }

        public static readonly DateTime FirstLoginPasswordChangeCutoffUtc = new DateTime(2026, 12, 23, 17, 0, 0, DateTimeKind.Utc); // 2026-12-24 00:00:00 +07:00

        public static bool IsFirstLoginPasswordChangeTarget(string? username)
        {
            var u = (username ?? "").Trim().ToUpperInvariant();
            return u == "MT" || u == "MT1" || u == "MT2" || u == "MT3" || u == "MT4" || u == "MT5";
        }

        public static bool ShouldEnforcePasswordChange(Models.AppUser? user)
        {
            if (user == null || !user.MustChangePassword) return false;
            return DateTime.UtcNow >= FirstLoginPasswordChangeCutoffUtc;
        }

        /// <summary>
        /// ตรวจสอบว่าเป็นรหัสผู้ใช้ทีมโมเดิร์นเทรด (เช่น MT, MT1-MT5, MTRD) หรือไม่
        /// </summary>
        public static bool IsModernTradeUsername(string? username)
        {
            var u = (username ?? "").Trim();
            if (string.IsNullOrEmpty(u)) return false;
            if (u.Equals("MTRD", StringComparison.OrdinalIgnoreCase) || u.Equals("MT", StringComparison.OrdinalIgnoreCase))
                return true;
            if (u.StartsWith("MT", StringComparison.OrdinalIgnoreCase) && u.Length > 2 && u.Skip(2).All(char.IsDigit))
                return true;
            return false;
        }

        /// <summary>
        /// ตรวจสอบว่าเป็นผู้ใช้งานโมเดิร์นเทรดหรือไม่ (ดูจากรหัสผู้ใช้ ตำแหน่ง หรือชื่อ)
        /// </summary>
        public static bool IsModernTradeUser(System.Security.Claims.ClaimsPrincipal? user)
        {
            if (user?.Identity?.IsAuthenticated != true) return false;
            if (IsModernTradeUsername(user.Identity.Name)) return true;

            var pos = (user.FindFirst("Position")?.Value ?? "").Trim();
            if (pos.Contains("โมเดิร์นเทรด")
                || pos.Contains("Modern Trade", StringComparison.OrdinalIgnoreCase)
                || pos.Contains("ModernTrade", StringComparison.OrdinalIgnoreCase))
                return true;

            var fullName = (user.FindFirst("FullName")?.Value ?? "").Trim();
            if (fullName.Contains("โมเดิร์นเทรด"))
                return true;

            return false;
        }

        /// <summary>
        /// ชื่อเมนูสรุปคำสั่งซื้อ: กลุ่มโมเดิร์นเทรดใช้ "สรุปคำสั่งซื้อ MT", รหัสอื่นใช้ "สรุปคำสั่งซื้อ"
        /// </summary>
        public static string GetOrderSummaryMenuTitle(System.Security.Claims.ClaimsPrincipal? user)
        {
            return IsModernTradeUser(user)
                ? "สรุปคำสั่งซื้อ MT"
                : "สรุปคำสั่งซื้อ";
        }

        /// <summary>
        /// ตรวจสอบว่าผู้ใช้ไม่มีลายน้ำและสามารถ Export PDF/Excel ได้
        /// </summary>
        public static bool CanExportWithoutWatermark(AppUser? user)
        {
            if (user == null || !user.IsActive) return false;
            var username = (user.Username ?? "").Trim();
            if (username.Equals("sale", StringComparison.OrdinalIgnoreCase) || username.Equals("MTRD", StringComparison.OrdinalIgnoreCase))
                return false;

            var role = (user.Role ?? "").Trim();
            bool isMasterAdmin = role.Equals("admin", StringComparison.OrdinalIgnoreCase)
                                 || username.Equals("admin", StringComparison.OrdinalIgnoreCase)
                                 || username.Equals("art", StringComparison.OrdinalIgnoreCase);
            if (isMasterAdmin) return true;

            var pos = (user.Position ?? "").Trim();
            bool isSalesRep = pos.Contains("ผู้แทน") || pos.Contains("พนักงานขาย") || pos.Equals("sale", StringComparison.OrdinalIgnoreCase);
            if (isSalesRep) return false;

            bool isManager = pos.Contains("ผู้จัดการ") || pos.Contains("manager", StringComparison.OrdinalIgnoreCase) || role.Equals("manager", StringComparison.OrdinalIgnoreCase);
            return isManager || (user.CanDownload && user.CanScreenCapture);
        }

        /// <summary>
        /// ตรวจสอบว่าบิลนี้เป็นบิลที่ชำระเงินครบแล้วหรือไม่
        /// </summary>
        public static bool IsBillPaid(SalesBill? bill, OutstandingDebt? debt)
        {
            // บิลที่ถูกยกเลิก ไม่ถือว่าเป็นบิลที่ชำระแล้วเด็ดขาด
            if (bill?.IsCancelled == true || debt?.Status == DebtStatus.Cancelled) return false;

            // บิลยอด 0.00 บาท (รายการไม่คิดเงิน) ไม่ถือเป็นบิลค้างชำระ และไม่แสดงสถานะชำระแล้ว
            if (bill != null && bill.TotalAmount <= 0 && (debt == null || debt.RemainingAmount <= 0)) return false;

            // หากยังมีการ์ดลูกหนี้ค้างชำระอยู่ (เช่น ยอดยกมาก่อนปี 2026 หรือบิลค้างทั่วไป) ต้องถือว่ายังไม่ชำระครบเสมอ
            if (debt != null
                && (debt.RemainingAmount > 0 || debt.Status == DebtStatus.Installment || (int)debt.Status == 100)
                && !debt.FullyPaidDate.HasValue
                && debt.Status != DebtStatus.PaidCash
                && debt.Status != DebtStatus.PaidTransfer
                && debt.Status != DebtStatus.PaidCheck
                && debt.Status != DebtStatus.Cancelled)
            {
                return false;
            }

            if (bill != null && (!string.IsNullOrEmpty(bill.ReceiptNo) || bill.IsFullyPaid)) return true;

            // ถ้าไม่อยู่ในตารางลูกหนี้ค้าง (debt == null):
            // - บิลเก่าก่อนปี 2026 ถือว่ารับชำระแล้ว
            // - บิลตั้งแต่ปี 2026 เป็นต้นไปที่ยังไม่มีเลขที่ใบเสร็จและยังไม่ถูกตั้ง IsFullyPaid ให้ถือว่ายังไม่รับชำระ
            if (debt == null)
            {
                return bill != null && bill.BillDate < new DateTime(2026, 1, 1);
            }

            if (debt.Status == DebtStatus.PaidCash || 
                debt.Status == DebtStatus.PaidTransfer || 
                debt.Status == DebtStatus.PaidCheck)
                return true;

            if (debt.FullyPaidDate.HasValue) return true;
            if (debt.RemainingAmount <= 0 && debt.Status != DebtStatus.Cancelled && debt.Status != DebtStatus.BadDebt) return true;

            return false;
        }

        /// <summary>
        /// ตรวจสอบรหัสผ่านสำหรับการเปลี่ยนสถานะบิลที่ชำระแล้ว:
        /// ผู้มีสิทธิ์: คุณธัญชนก, คุณกุลยา, admin, หัวหน้า, ผู้บริหาร หรือผู้ได้รับสิทธิ์ CanChangePaidBillStatus / CanRestoreCancelledBill
        /// สามารถใช้รหัสผ่านของผู้ใช้เอง หรือรหัสผ่านสำรอง 029030445Rd*
        /// </summary>
        public static async Task<(bool IsValid, string ApproverName)> VerifyPaidBillApproverPasswordAsync(AppDbContext db, string? password)
        {
            if (string.IsNullOrWhiteSpace(password)) return (false, "");
            string cleanPwd = password.Trim();

            // 1. รหัสผ่านสำรอง (Backup password)
            if (cleanPwd == MasterPasswordBackup || cleanPwd == MasterPasswordOld)
            {
                return (true, "รหัสผ่านสำรอง (029030445Rd*)");
            }

            // 2. ดึงเฉพาะบัญชี: admin, คุณธัญชนก, คุณกุลยา, หัวหน้า, ผู้บริหาร หรือผู้ได้รับสิทธิ์ CanChangePaidBillStatus / CanRestoreCancelledBill
            var approverUsers = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && (
                    (u.Role != null && (u.Role.ToLower() == "admin" || u.Role.ToLower() == "administrator")) ||
                    u.Username == "admin" ||
                    u.Username == "ART" ||
                    u.Username == "Kullaya" ||
                    (u.Position != null && (u.Position.Contains("หัวหน้า") || u.Position.Contains("ผู้บริหาร"))) ||
                    (u.FullName != null && (u.FullName.Contains("ธัญชนก") || u.FullName.Contains("กุลยา") || u.FullName.Contains("ปภาวดี"))) ||
                    u.CanChangePaidBillStatus ||
                    u.CanRestoreCancelledBill
                ))
                .ToListAsync();

            return CheckUserPasswordMatch(approverUsers, cleanPwd);
        }

        /// <summary>
        /// ตรวจสอบรหัสผ่านสำหรับการเปลี่ยนสถานะบิลจากค้างปกติเป็นบิลส่งกลับบัญชี และบิลส่งไปจัดส่ง:
        /// ผู้มีสิทธิ์: คุณธัญชนก, คุณกุลยา, admin, หัวหน้า, ผู้บริหาร, คุณวนิดา หรือได้รับสิทธิ์ CanManageReturnedBills / CanCancelBill
        /// สามารถใช้รหัสผ่านของผู้ใช้เอง หรือรหัสผ่านสำรอง 029030445Rd*
        /// </summary>
        public static async Task<(bool IsValid, string ApproverName)> VerifyReturnedBillApproverPasswordAsync(AppDbContext db, string? password)
        {
            if (string.IsNullOrWhiteSpace(password)) return (false, "");
            string cleanPwd = password.Trim();

            // 1. รหัสผ่านสำรอง (Backup password)
            if (cleanPwd == MasterPasswordBackup || cleanPwd == MasterPasswordOld)
            {
                return (true, "รหัสผ่านสำรอง (029030445Rd*)");
            }

            // 2. ดึงเฉพาะบัญชี: admin, คุณธัญชนก, คุณกุลยา, หัวหน้า, ผู้บริหาร, คุณวนิดา
            var approverUsers = await db.Users.AsNoTracking()
                .Where(u => u.IsActive && (
                    (u.Role != null && (u.Role.ToLower() == "admin" || u.Role.ToLower() == "administrator")) ||
                    u.Username == "admin" ||
                    u.Username == "ART" ||
                    u.Username == "Kullaya" ||
                    u.Username == "nid" ||
                    (u.Position != null && (u.Position.Contains("หัวหน้า") || u.Position.Contains("ผู้บริหาร"))) ||
                    (u.FullName != null && (u.FullName.Contains("ธัญชนก") || u.FullName.Contains("กุลยา") || u.FullName.Contains("วนิดา") || u.FullName.Contains("ปภาวดี"))) ||
                    u.CanManageReturnedBills ||
                    u.CanCancelBill
                ))
                .ToListAsync();

            return CheckUserPasswordMatch(approverUsers, cleanPwd);
        }

        /// <summary>
        /// เข้ากันได้กับโค้ดเดิม: ตรวจสอบรหัสผ่านผู้อนุมัติ
        /// </summary>
        public static Task<(bool IsValid, string ApproverName)> VerifyApproverPasswordAsync(AppDbContext db, string? password, bool isForReturnedBill = false)
        {
            return isForReturnedBill
                ? VerifyReturnedBillApproverPasswordAsync(db, password)
                : VerifyPaidBillApproverPasswordAsync(db, password);
        }

        private static (bool IsValid, string ApproverName) CheckUserPasswordMatch(System.Collections.Generic.List<AppUser> users, string cleanPwd)
        {
            foreach (var u in users)
            {
                if (string.IsNullOrEmpty(u.PasswordHash)) continue;

                bool isMatch = false;
                try
                {
                    isMatch = BCrypt.Net.BCrypt.Verify(cleanPwd, u.PasswordHash);
                }
                catch { }

                if (!isMatch)
                {
                    try
                    {
                        var sha = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(cleanPwd)));
                        if (sha == u.PasswordHash || cleanPwd == u.PasswordHash) isMatch = true;
                    }
                    catch { }
                }

                if (isMatch)
                {
                    string roleDesc;
                    string lowerRole = (u.Role ?? "").Trim().ToLower();
                    if (lowerRole == "admin" || lowerRole == "administrator" || 
                        u.Username.Equals("admin", StringComparison.OrdinalIgnoreCase) || 
                        u.Username.Equals("ART", StringComparison.OrdinalIgnoreCase) ||
                        (u.FullName != null && u.FullName.Contains("ปภาวดี")))
                    {
                        roleDesc = (u.FullName != null && u.FullName.Contains("ธัญชนก")) 
                            ? "คุณธัญชนก / ผู้ดูแลระบบ" 
                            : "ผู้ดูแลระบบ (Admin)";
                    }
                    else if (u.Username.Equals("Kullaya", StringComparison.OrdinalIgnoreCase) || 
                             (u.FullName != null && u.FullName.Contains("กุลยา")))
                    {
                        roleDesc = "คุณกุลยา (ผู้บริหาร)";
                    }
                    else if (u.Position != null && u.Position.Contains("ผู้บริหาร"))
                    {
                        roleDesc = "ผู้บริหาร";
                    }
                    else if (u.Position != null && u.Position.Contains("หัวหน้า"))
                    {
                        roleDesc = $"หัวหน้า ({u.Position})";
                    }
                    else if (u.Username.Equals("nid", StringComparison.OrdinalIgnoreCase) || 
                             (u.FullName != null && u.FullName.Contains("วนิดา")))
                    {
                        roleDesc = "คุณวนิดา";
                    }
                    else if (u.FullName != null && u.FullName.Contains("ธัญชนก"))
                    {
                        roleDesc = "คุณธัญชนก";
                    }
                    else
                    {
                        roleDesc = "ผู้มีสิทธิ์";
                    }

                    return (true, $"{u.FullName ?? u.Username} ({roleDesc})");
                }
            }
            return (false, "");
        }
    }
}
