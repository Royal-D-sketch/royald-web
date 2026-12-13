using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using RoyalD.Web.Models;
using RoyalD.Web.Services;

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
            int pageSize = 50)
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
            int pageSize = 50)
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
    }
}
