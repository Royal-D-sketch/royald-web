using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RoyalD.Web.Models;

namespace RoyalD.Web.Services
{
    public class CustomerListItem
    {
        public string CustomerCode { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string TaxId { get; set; } = string.Empty;
        public string Branch { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string DeliveryAddress { get; set; } = string.Empty;
        public string District { get; set; } = string.Empty;
        public string Province { get; set; } = string.Empty;
        public string CleanProvince { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string SalesRep { get; set; } = string.Empty;
        public string CleanSalesRep { get; set; } = string.Empty;
        public DateTime? LastBillDate { get; set; }
        public decimal OutstandingAmount { get; set; }
        public int OutstandingBillCount { get; set; }
        public bool HasDifferentDeliveryAddress =>
            !string.IsNullOrWhiteSpace(DeliveryAddress) &&
            !string.Equals(DeliveryAddress.Trim(), Address.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public class CustomerQueryResult
    {
        public List<CustomerListItem> Items { get; set; } = new();
        public int TotalCount { get; set; }
        public List<string> AvailableProvinces { get; set; } = new();
        public List<string> AvailableSalesReps { get; set; } = new();
    }

    public class CustomerService
    {
        private readonly AppDbContext _db;
        private readonly IMemoryCache _cache;
        private const string CacheKey = "all_customers_enriched_v2";

        private static bool IsValidCustomerRecord(string? code, string? name, string? taxId)
        {
            var c = (code ?? "").Trim();
            var n = (name ?? "").Trim();
            var t = (taxId ?? "").Trim();

            if (string.IsNullOrWhiteSpace(c) || string.IsNullOrWhiteSpace(n))
                return false;

            if (c.Contains("<<") || c.Contains(">>") || c.Contains("end of report", StringComparison.OrdinalIgnoreCase))
                return false;

            if (c.Contains('/') || c.Contains(':') || c.StartsWith("รหัส") || c.StartsWith("วันที่") || c.StartsWith("รวม") || c.StartsWith("หน้า"))
                return false;

            if (t.Equals("Page", StringComparison.OrdinalIgnoreCase))
                return false;

            // ตัดแถวเวลา เช่น 08:16:22
            if (System.Text.RegularExpressions.Regex.IsMatch(n, @"^\d{1,2}:\d{2}(:\d{2})?$"))
                return false;

            return true;
        }

        public CustomerService(AppDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public void InvalidateCache()
        {
            _cache.Remove(CacheKey);
        }

        public async Task<List<CustomerListItem>> GetAllEnrichedCustomersAsync()
        {
            return await _cache.GetOrCreateAsync(CacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);

                var customers = await _db.Customers
                    .AsNoTracking()
                    .Select(c => new
                    {
                        c.CustomerCode,
                        c.Name,
                        c.TaxId,
                        c.Branch,
                        c.Address,
                        c.DeliveryAddress,
                        c.District,
                        c.Province,
                        c.Phone,
                        c.SalesRep
                    })
                    .ToListAsync();

                // ดึงผู้แทนขายล่าสุดและวันที่บิลล่าสุดต่อรหัสลูกค้าจาก SalesBills
                var latestBillByCust = await _db.SalesBills
                    .AsNoTracking()
                    .Where(b => !b.IsCancelled && !string.IsNullOrEmpty(b.CustomerCode))
                    .GroupBy(b => b.CustomerCode)
                    .Select(g => new
                    {
                        CustomerCode = g.Key,
                        LastBillDate = g.Max(x => x.BillDate),
                        SalesRep = g.OrderByDescending(x => x.BillDate)
                                    .Select(x => x.SalesRep)
                                    .FirstOrDefault(r => !string.IsNullOrEmpty(r)) ?? ""
                    })
                    .ToDictionaryAsync(x => x.CustomerCode, x => x, StringComparer.OrdinalIgnoreCase);

                // ดึงยอดลูกหนี้ค้างชำระปัจจุบันต่อรหัสลูกค้า
                var debtSummaryByCust = await _db.OutstandingDebts
                    .AsNoTracking()
                    .Where(d => d.Status != DebtStatus.Cancelled && d.RemainingAmount > 0 &&
                                d.Status != DebtStatus.PaidTransfer &&
                                d.Status != DebtStatus.PaidCash &&
                                d.Status != DebtStatus.PaidCheck)
                    .GroupBy(d => d.CustomerCode)
                    .Select(g => new
                    {
                        CustomerCode = g.Key,
                        TotalRemaining = g.Sum(x => x.RemainingAmount),
                        BillCount = g.Count(),
                        SalesRep = g.OrderByDescending(x => x.BillDate)
                                    .Select(x => x.SalesRep)
                                    .FirstOrDefault(r => !string.IsNullOrEmpty(r)) ?? ""
                    })
                    .ToDictionaryAsync(x => x.CustomerCode, x => x, StringComparer.OrdinalIgnoreCase);

                var result = new List<CustomerListItem>(customers.Count);
                foreach (var c in customers)
                {
                    if (!IsValidCustomerRecord(c.CustomerCode, c.Name, c.TaxId))
                        continue;

                    latestBillByCust.TryGetValue(c.CustomerCode, out var billInfo);
                    debtSummaryByCust.TryGetValue(c.CustomerCode, out var debtInfo);

                    string rep = !string.IsNullOrWhiteSpace(c.SalesRep)
                        ? c.SalesRep.Trim()
                        : (!string.IsNullOrWhiteSpace(billInfo?.SalesRep)
                            ? billInfo.SalesRep.Trim()
                            : (debtInfo?.SalesRep?.Trim() ?? ""));

                    string prov = (c.Province ?? "").Trim();
                    string cleanProv = RegionHelper.CleanProvinceName(prov);

                    result.Add(new CustomerListItem
                    {
                        CustomerCode = (c.CustomerCode ?? "").Trim(),
                        Name = (c.Name ?? "").Trim(),
                        TaxId = (c.TaxId ?? "").Trim(),
                        Branch = (c.Branch ?? "").Trim(),
                        Address = (c.Address ?? "").Trim(),
                        DeliveryAddress = (c.DeliveryAddress ?? "").Trim(),
                        District = (c.District ?? "").Trim(),
                        Province = prov,
                        CleanProvince = string.IsNullOrWhiteSpace(cleanProv) ? prov : cleanProv,
                        Phone = (c.Phone ?? "").Trim(),
                        SalesRep = rep,
                        CleanSalesRep = SalesRepHelper.CleanThai(rep),
                        LastBillDate = billInfo?.LastBillDate,
                        OutstandingAmount = debtInfo?.TotalRemaining ?? 0m,
                        OutstandingBillCount = debtInfo?.BillCount ?? 0
                    });
                }

                return result
                    .OrderBy(x => x.CleanProvince)
                    .ThenBy(x => x.Name)
                    .ToList();
            }) ?? new List<CustomerListItem>();
        }

        public async Task<CustomerQueryResult> QueryCustomersAsync(
            string? search = null,
            string? customerCode = null,
            string? customerName = null,
            List<string>? selectedProvinces = null,
            List<string>? allowedFilterReps = null,
            string? userAllowedRegion = null,
            string? userAllowedProvinces = null,
            string? userAllowedDistricts = null,
            List<string>? userAssignedReps = null,
            bool isRestricted = false)
        {
            var all = await GetAllEnrichedCustomersAsync();
            IEnumerable<CustomerListItem> query = all;

            // 1. บังคับสิทธิ์ระดับผู้ใช้ (Territory & SalesRep Lock ฝั่ง Server)
            if (isRestricted)
            {
                if (!string.IsNullOrWhiteSpace(userAllowedRegion) || !string.IsNullOrWhiteSpace(userAllowedProvinces))
                {
                    var allowedProvSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    if (!string.IsNullOrWhiteSpace(userAllowedRegion))
                    {
                        foreach (var p in RegionHelper.GetMatchingProvinces(userAllowedRegion))
                            allowedProvSet.Add(p);
                    }
                    if (!string.IsNullOrWhiteSpace(userAllowedProvinces))
                    {
                        var raw = userAllowedProvinces.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Trim());
                        foreach (var p in RegionHelper.ExpandProvinceVariants(raw))
                            allowedProvSet.Add(p);
                    }
                    if (allowedProvSet.Count > 0)
                    {
                        query = query.Where(c => allowedProvSet.Contains(c.Province) || allowedProvSet.Contains(c.CleanProvince));
                    }
                }

                if (!string.IsNullOrWhiteSpace(userAllowedDistricts))
                {
                    var rawDist = userAllowedDistricts.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim());
                    var allowedDist = RegionHelper.ExpandDistrictVariants(rawDist);
                    if (allowedDist != null && allowedDist.Count > 0)
                    {
                        var distSet = new HashSet<string>(allowedDist, StringComparer.OrdinalIgnoreCase);
                        query = query.Where(c => distSet.Contains(c.District));
                    }
                }

                if (userAssignedReps != null && userAssignedReps.Count > 0)
                {
                    var cleanAssigned = userAssignedReps
                        .Select(SalesRepHelper.CleanThai)
                        .Where(s => !string.IsNullOrEmpty(s))
                        .ToHashSet(StringComparer.OrdinalIgnoreCase);

                    query = query.Where(c =>
                        !string.IsNullOrEmpty(c.CleanSalesRep) &&
                        (cleanAssigned.Contains(c.CleanSalesRep) ||
                         cleanAssigned.Any(r => c.CleanSalesRep.Contains(r, StringComparison.OrdinalIgnoreCase))));
                }
            }

            // เก็บรายการจังหวัดและผู้แทนที่มีสิทธิ์ดูได้ทั้งหมด (ก่อนกรองตาม Filter ที่ผู้ใช้เลือก)
            var authorizedList = query.ToList();
            var availableProvinces = authorizedList
                .Select(c => c.CleanProvince)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p)
                .ToList();

            var availableReps = authorizedList
                .Select(c => c.SalesRep)
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(r => r)
                .ToList();

            IEnumerable<CustomerListItem> filtered = authorizedList;

            // 2. กรองตามจังหวัดที่เลือก (รองรับเลือกหลายจังหวัดพร้อมกัน)
            if (selectedProvinces != null && selectedProvinces.Count > 0)
            {
                var expandedSelected = RegionHelper.ExpandProvinceVariants(selectedProvinces)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var p in selectedProvinces) expandedSelected.Add(p.Trim());

                filtered = filtered.Where(c =>
                    expandedSelected.Contains(c.Province) ||
                    expandedSelected.Contains(c.CleanProvince));
            }

            // 3. กรองตามผู้แทนขายที่เลือก (ใช้ร่วมกับจังหวัดได้พร้อมกัน)
            if (allowedFilterReps != null && allowedFilterReps.Count > 0)
            {
                var cleanFilterReps = allowedFilterReps
                    .Select(SalesRepHelper.CleanThai)
                    .Where(s => !string.IsNullOrEmpty(s))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);

                filtered = filtered.Where(c =>
                    !string.IsNullOrEmpty(c.CleanSalesRep) &&
                    (cleanFilterReps.Contains(c.CleanSalesRep) ||
                     cleanFilterReps.Any(r => c.CleanSalesRep.Contains(r, StringComparison.OrdinalIgnoreCase))));
            }

            // 4. กรองรหัสลูกค้าเฉพาะเจาะจง
            if (!string.IsNullOrWhiteSpace(customerCode))
            {
                var codeTerm = customerCode.Trim();
                filtered = filtered.Where(c =>
                    c.CustomerCode.Contains(codeTerm, StringComparison.OrdinalIgnoreCase));
            }

            // 5. กรองชื่อลูกค้าเฉพาะเจาะจง
            if (!string.IsNullOrWhiteSpace(customerName))
            {
                var nameTerm = customerName.Trim();
                filtered = filtered.Where(c =>
                    c.Name.Contains(nameTerm, StringComparison.OrdinalIgnoreCase));
            }

            // 6. ช่องค้นหาด่วน (รหัส, ชื่อ, TaxId, เบอร์โทร, ที่อยู่)
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                filtered = filtered.Where(c =>
                    c.CustomerCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.TaxId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.Phone.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.District.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.Province.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            var finalItems = filtered.ToList();

            return new CustomerQueryResult
            {
                Items = finalItems,
                TotalCount = finalItems.Count,
                AvailableProvinces = availableProvinces,
                AvailableSalesReps = availableReps
            };
        }
    }
}
