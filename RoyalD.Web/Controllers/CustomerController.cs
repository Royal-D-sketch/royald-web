using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using RoyalD.Web.Models;
using RoyalD.Web.Services;
using System.Drawing;

namespace RoyalD.Web.Controllers
{
    [Authorize]
    public class CustomerController : Controller
    {
        private readonly AppDbContext _db;
        private readonly IMemoryCache _cache;
        private readonly CustomerService _customerService;

        public CustomerController(AppDbContext db, IMemoryCache cache, CustomerService customerService)
        {
            _db = db;
            _cache = cache;
            _customerService = customerService;
        }

        private async Task<(bool isRestricted, string? allowedRegion, string? allowedProvinces, string? allowedDistricts, List<string>? assignedReps)> GetUserScopeAsync()
        {
            var currentUser = await UserCacheHelper.GetCurrentUserAsync(_db, _cache, User.Identity?.Name);
            var usernameLower = User.Identity?.Name?.ToLower() ?? "";
            bool isAdmin = User.IsInRole("admin") || User.IsInRole("Admin") || usernameLower == "admin" || usernameLower == "art" ||
                           (currentUser?.Role?.Equals("admin", StringComparison.OrdinalIgnoreCase) ?? false);

            if (isAdmin || currentUser == null)
            {
                return (false, null, null, null, null);
            }

            string? allowedRegion = !string.IsNullOrWhiteSpace(currentUser.AllowedRegion) ? currentUser.AllowedRegion : null;
            string? allowedProvinces = !string.IsNullOrWhiteSpace(currentUser.AllowedProvinces) ? currentUser.AllowedProvinces : null;
            string? allowedDistricts = !string.IsNullOrWhiteSpace(currentUser.AllowedDistricts) ? currentUser.AllowedDistricts : null;

            List<string>? assignedReps = null;
            if (!string.IsNullOrWhiteSpace(currentUser.SalesRepCode))
            {
                var allDbReps = await SalesRepHelper.GetAllKnownSalesRepsAsync(_db, _cache);
                var resolved = SalesRepHelper.GetAssignedSalesReps(currentUser.SalesRepCode, allDbReps);
                if (resolved.Count > 0)
                {
                    assignedReps = resolved;
                }
            }

            return (true, allowedRegion, allowedProvinces, allowedDistricts, assignedReps);
        }

        public async Task<IActionResult> Index(
            string? search = null,
            string? customerCode = null,
            string? customerName = null,
            string? region = null,
            string[]? provinces = null,
            string[]? districts = null,
            string[]? salesReps = null,
            int page = 1,
            int pageSize = 30)
        {
            var (isRestricted, allowedRegion, allowedProvinces, allowedDistricts, assignedReps) = await GetUserScopeAsync();

            var selectedProvs = provinces?.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedDists = districts?.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedReps = salesReps?.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct().ToList() ?? new List<string>();

            var result = await _customerService.QueryCustomersAsync(
                search: search,
                customerCode: customerCode,
                customerName: customerName,
                region: region,
                selectedProvinces: selectedProvs,
                selectedDistricts: selectedDists,
                allowedFilterReps: selectedReps,
                userAllowedRegion: allowedRegion,
                userAllowedProvinces: allowedProvinces,
                userAllowedDistricts: allowedDistricts,
                userAssignedReps: assignedReps,
                isRestricted: isRestricted
            );

            if (page < 1) page = 1;
            if (pageSize < 10) pageSize = 50;
            int totalPages = (int)Math.Ceiling(result.TotalCount / (double)pageSize);
            if (totalPages > 0 && page > totalPages) page = totalPages;

            var pagedItems = result.Items
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            ViewBag.Search = search;
            ViewBag.CustomerCode = customerCode;
            ViewBag.CustomerName = customerName;
            ViewBag.SelectedRegion = region ?? "";
            ViewBag.SelectedProvinces = selectedProvs;
            ViewBag.SelectedDistricts = selectedDists;
            ViewBag.SelectedSalesReps = selectedReps;
            ViewBag.AvailableRegions = result.AvailableRegions;
            ViewBag.AvailableProvinces = result.AvailableProvinces;
            ViewBag.AvailableDistricts = result.AvailableDistricts;
            ViewBag.AvailableSalesReps = result.AvailableSalesReps;
            ViewBag.TotalCount = result.TotalCount;
            ViewBag.Page = page;
            ViewBag.PageSize = pageSize;
            ViewBag.TotalPages = totalPages;
            ViewBag.IsRestricted = isRestricted;
            ViewBag.AllowedRegion = allowedRegion;
            ViewBag.AllowedProvinces = allowedProvinces;
            ViewBag.AllowedDistricts = allowedDistricts;

            return View(pagedItems);
        }

        [HttpGet]
        public async Task<IActionResult> SearchApi(
            string? search = null,
            string? customerCode = null,
            string? customerName = null,
            string? region = null,
            string[]? provinces = null,
            string[]? districts = null,
            string[]? salesReps = null,
            int page = 1,
            int pageSize = 30)
        {
            var (isRestricted, allowedRegion, allowedProvinces, allowedDistricts, assignedReps) = await GetUserScopeAsync();

            var selectedProvs = provinces?.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedDists = districts?.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedReps = salesReps?.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct().ToList() ?? new List<string>();

            var result = await _customerService.QueryCustomersAsync(
                search: search,
                customerCode: customerCode,
                customerName: customerName,
                region: region,
                selectedProvinces: selectedProvs,
                selectedDistricts: selectedDists,
                allowedFilterReps: selectedReps,
                userAllowedRegion: allowedRegion,
                userAllowedProvinces: allowedProvinces,
                userAllowedDistricts: allowedDistricts,
                userAssignedReps: assignedReps,
                isRestricted: isRestricted
            );

            if (page < 1) page = 1;
            if (pageSize < 10) pageSize = 50;
            int totalPages = (int)Math.Ceiling(result.TotalCount / (double)pageSize);
            if (totalPages > 0 && page > totalPages) page = totalPages;

            var pagedItems = result.Items
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToList();

            return Json(new
            {
                items = pagedItems,
                totalCount = result.TotalCount,
                page,
                pageSize,
                totalPages
            });
        }

        private async Task<bool> CanUserDownloadAsync()
        {
            var currentUser = await UserCacheHelper.GetCurrentUserAsync(_db, _cache, User.Identity?.Name);
            var usernameLower = User.Identity?.Name?.ToLower() ?? "";
            bool isAdmin = User.IsInRole("admin") || User.IsInRole("Admin") || usernameLower == "admin" || usernameLower == "art" ||
                           (currentUser?.Role?.Equals("admin", StringComparison.OrdinalIgnoreCase) ?? false);
            if (isAdmin) return true;

            var pos = (currentUser?.Position ?? "").Trim();
            bool isSalesRep = pos == "ผู้แทนขาย" || pos == "พนักงานขาย" || pos.Contains("ผู้แทน") || pos.Contains("พนักงานขาย");
            if (isSalesRep) return false;

            bool isManager = pos.Contains("ผู้จัดการ") || pos.ToLower().Contains("manager") || (currentUser?.Role?.Equals("manager", StringComparison.OrdinalIgnoreCase) ?? false);
            return isManager || currentUser?.CanDownload == true;
        }

        [HttpGet]
        public async Task<IActionResult> ExportExcel(
            string? search = null,
            string? customerCode = null,
            string? customerName = null,
            string? region = null,
            string[]? provinces = null,
            string[]? districts = null,
            string[]? salesReps = null)
        {
            if (!await CanUserDownloadAsync()) return Forbid();

            var (isRestricted, allowedRegion, allowedProvinces, allowedDistricts, assignedReps) = await GetUserScopeAsync();
            var selectedProvs = provinces?.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedDists = districts?.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedReps = salesReps?.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct().ToList() ?? new List<string>();

            var result = await _customerService.QueryCustomersAsync(
                search: search,
                customerCode: customerCode,
                customerName: customerName,
                region: region,
                selectedProvinces: selectedProvs,
                selectedDistricts: selectedDists,
                allowedFilterReps: selectedReps,
                userAllowedRegion: allowedRegion,
                userAllowedProvinces: allowedProvinces,
                userAllowedDistricts: allowedDistricts,
                userAssignedReps: assignedReps,
                isRestricted: isRestricted
            );

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var package = new ExcelPackage();
            var ws = package.Workbook.Worksheets.Add("Customers");

            // ตั้งค่าหน้ากระดาษ A4 แนวนอน และบีบให้พอดี 1 หน้ากว้าง
            ws.PrinterSettings.PaperSize = ePaperSize.A4;
            ws.PrinterSettings.Orientation = eOrientation.Landscape;
            ws.PrinterSettings.FitToPage = true;
            ws.PrinterSettings.FitToWidth = 1;
            ws.PrinterSettings.FitToHeight = 0;

            ws.Cells["A1:K1"].Merge = true;
            ws.Cells["A1"].Value = "บริษัท รอแยล-ดี (ไทยแลนด์) จำกัด — ข้อมูลลูกค้า (Customer Master)";
            ws.Cells["A1"].Style.Font.Name = "Sarabun";
            ws.Cells["A1"].Style.Font.Size = 14;
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A2:K2"].Merge = true;
            ws.Cells["A2"].Value = $"พิมพ์ ณ วันที่ {DateTime.Now:dd/MM/yyyy HH:mm} น. | จำนวนทั้งหมด {result.TotalCount:N0} ราย";
            ws.Cells["A2"].Style.Font.Name = "Sarabun";
            ws.Cells["A2"].Style.Font.Size = 10;
            ws.Cells["A2"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            string[] headers = new[] { "#", "รหัสลูกค้า", "ชื่อลูกค้า", "สาขา", "เลขประจำตัวผู้เสียภาษี", "ที่อยู่เปิดบิล", "ที่อยู่จัดส่ง", "เขต/อำเภอ", "จังหวัด", "เบอร์โทร", "ผู้แทนขาย" };
            double[] colWidths = new[] { 6.0, 13.0, 26.0, 12.0, 17.0, 34.0, 30.0, 16.0, 16.0, 16.0, 16.0 };

            for (int i = 0; i < headers.Length; i++)
            {
                ws.Column(i + 1).Width = colWidths[i];
                var c = ws.Cells[4, i + 1];
                c.Value = headers[i];
                c.Style.Font.Name = "Sarabun";
                c.Style.Font.Size = 10;
                c.Style.Font.Bold = true;
                c.Style.Font.Color.SetColor(Color.White);
                c.Style.Fill.PatternType = ExcelFillStyle.Solid;
                c.Style.Fill.BackgroundColor.SetColor(Color.FromArgb(15, 118, 110));
                c.Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                c.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
                c.Style.WrapText = true;
                c.Style.Border.BorderAround(ExcelBorderStyle.Thin);
            }
            ws.Row(4).Height = 26;

            int rowIdx = 5;
            for (int idx = 0; idx < result.Items.Count; idx++)
            {
                var item = result.Items[idx];
                ws.Cells[rowIdx, 1].Value = idx + 1;
                ws.Cells[rowIdx, 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                ws.Cells[rowIdx, 2].Value = item.CustomerCode;
                ws.Cells[rowIdx, 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                ws.Cells[rowIdx, 3].Value = item.Name;
                ws.Cells[rowIdx, 4].Value = item.Branch;
                ws.Cells[rowIdx, 5].Value = item.TaxId;
                ws.Cells[rowIdx, 5].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
                ws.Cells[rowIdx, 6].Value = item.Address;
                ws.Cells[rowIdx, 7].Value = item.HasDifferentDeliveryAddress ? item.DeliveryAddress : "";
                ws.Cells[rowIdx, 8].Value = item.District;
                ws.Cells[rowIdx, 9].Value = item.CleanProvince;
                ws.Cells[rowIdx, 10].Value = item.Phone;
                ws.Cells[rowIdx, 11].Value = item.SalesRep;

                for (int col = 1; col <= headers.Length; col++)
                {
                    var cell = ws.Cells[rowIdx, col];
                    cell.Style.Font.Name = "Sarabun";
                    cell.Style.Font.Size = 10;
                    cell.Style.WrapText = true;
                    cell.Style.VerticalAlignment = ExcelVerticalAlignment.Top;
                    cell.Style.Border.BorderAround(ExcelBorderStyle.Thin, Color.FromArgb(203, 213, 225));
                }
                rowIdx++;
            }

            ws.View.FreezePanes(5, 1);
            var bytes = package.GetAsByteArray();
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"Customers_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        }

        [HttpGet]
        public async Task<IActionResult> ExportPdf(
            string? search = null,
            string? customerCode = null,
            string? customerName = null,
            string? region = null,
            string[]? provinces = null,
            string[]? districts = null,
            string[]? salesReps = null)
        {
            if (!await CanUserDownloadAsync()) return Forbid();

            var (isRestricted, allowedRegion, allowedProvinces, allowedDistricts, assignedReps) = await GetUserScopeAsync();
            var selectedProvs = provinces?.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedDists = districts?.Where(d => !string.IsNullOrWhiteSpace(d)).Select(d => d.Trim()).Distinct().ToList() ?? new List<string>();
            var selectedReps = salesReps?.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).Distinct().ToList() ?? new List<string>();

            var result = await _customerService.QueryCustomersAsync(
                search: search,
                customerCode: customerCode,
                customerName: customerName,
                region: region,
                selectedProvinces: selectedProvs,
                selectedDistricts: selectedDists,
                allowedFilterReps: selectedReps,
                userAllowedRegion: allowedRegion,
                userAllowedProvinces: allowedProvinces,
                userAllowedDistricts: allowedDistricts,
                userAssignedReps: assignedReps,
                isRestricted: isRestricted
            );

            ViewBag.PrintedBy = User.FindFirst("FullName")?.Value ?? User.Identity?.Name ?? "Admin";
            ViewBag.Region = region;
            ViewBag.Provinces = selectedProvs;
            ViewBag.Districts = selectedDists;
            ViewBag.SalesReps = selectedReps;

            return View("PrintCustomersPdf", result.Items);
        }
    }
}
