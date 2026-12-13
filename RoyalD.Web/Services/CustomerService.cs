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
        public List<string> AvailableRegions { get; set; } = new();
        public List<string> AvailableProvinces { get; set; } = new();
        public List<string> AvailableDistricts { get; set; } = new();
        public List<string> AvailableSalesReps { get; set; } = new();
    }

    public class CustomerService
    {
        private readonly AppDbContext _db;
        private readonly IMemoryCache _cache;
        public const string CacheKey = "all_customers_enriched_v4";

        public CustomerService(AppDbContext db, IMemoryCache cache)
        {
            _db = db;
            _cache = cache;
        }

        public void InvalidateCache()
        {
            _cache.Remove(CacheKey);
        }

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

            if (System.Text.RegularExpressions.Regex.IsMatch(n, @"^\d{1,2}:\d{2}(:\d{2})?$"))
                return false;

            return true;
        }

        public static (string Province, string District) ExtractProvinceAndDistrictFromText(string? address, string? deliveryAddress, string? name)
        {
            string combined = $"{address} {deliveryAddress} {name}".Trim();
            if (string.IsNullOrWhiteSpace(combined)) return ("", "");

            string foundProv = "";
            string foundDist = "";

            // 1. ตรวจหาชื่อจังหวัดโดยตรงก่อน
            foreach (var prov in RegionHelper.AllThailandProvinces)
            {
                if (combined.Contains(prov, StringComparison.OrdinalIgnoreCase))
                {
                    foundProv = prov;
                    break;
                }
            }
            if (string.IsNullOrEmpty(foundProv))
            {
                if (combined.Contains("อยุธยา", StringComparison.OrdinalIgnoreCase))
                    foundProv = "พระนครศรีอยุธยา";
                else if (combined.Contains("กรุงเทพ", StringComparison.OrdinalIgnoreCase) || combined.Contains("กทม", StringComparison.OrdinalIgnoreCase) || combined.Contains("แขวง", StringComparison.OrdinalIgnoreCase))
                    foundProv = "กรุงเทพมหานคร";
            }

            // 2. ถ้าเจอจังหวัดแล้ว ลองหาเขต/อำเภอภายในจังหวัดนั้น
            if (!string.IsNullOrEmpty(foundProv) && ThailandDistrictData.All.TryGetValue(foundProv, out var provDists))
            {
                foreach (var d in provDists.OrderByDescending(x => x.Length))
                {
                    if (combined.Contains(d, StringComparison.OrdinalIgnoreCase))
                    {
                        foundDist = d;
                        break;
                    }
                }
            }
            else if (string.IsNullOrEmpty(foundProv))
            {
                // 3. ถ้ายังไม่เจอจังหวัด ให้ค้นหาจากอำเภอ/เขตเฉพาะตัว (ความยาว >= 4 เพื่อลดการชนคำทั่วไป)
                foreach (var kv in ThailandDistrictData.All)
                {
                    foreach (var d in kv.Value.OrderByDescending(x => x.Length))
                    {
                        if (d.StartsWith("เมือง") || d.Length < 4) continue;
                        if (combined.Contains($"อ.{d}", StringComparison.OrdinalIgnoreCase) ||
                            combined.Contains($"อ. {d}", StringComparison.OrdinalIgnoreCase) ||
                            combined.Contains($"อำเภอ{d}", StringComparison.OrdinalIgnoreCase) ||
                            combined.Contains($"เขต{d}", StringComparison.OrdinalIgnoreCase) ||
                            combined.Contains($"เขต {d}", StringComparison.OrdinalIgnoreCase) ||
                            (d.Length >= 5 && combined.Contains(d, StringComparison.OrdinalIgnoreCase)))
                        {
                            foundProv = kv.Key;
                            foundDist = d;
                            break;
                        }
                    }
                    if (!string.IsNullOrEmpty(foundProv)) break;
                }
            }

            return (foundProv, foundDist);
        }

        public async Task<List<CustomerListItem>> GetAllEnrichedCustomersAsync()
        {
            return await _cache.GetOrCreateAsync(CacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);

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

                // ดึงผู้แทนขาย จังหวัด เขต/อำเภอ เบอร์โทร ล่าสุดต่อรหัสลูกค้าจาก SalesBills (ย้อนหลัง 2 ปีเพื่อความเร็ว)
                var cutoffBillDate = DateTime.Today.AddYears(-2);
                var billRows = await _db.SalesBills
                    .AsNoTracking()
                    .Where(b => !b.IsCancelled && b.BillDate >= cutoffBillDate && !string.IsNullOrEmpty(b.CustomerCode))
                    .Select(b => new
                    {
                        b.CustomerCode,
                        b.CustomerName,
                        b.BillDate,
                        b.SalesRep,
                        b.Province,
                        b.District,
                        b.Phone
                    })
                    .ToListAsync();

                var latestBillByCust = billRows
                    .Where(b => !string.IsNullOrWhiteSpace(b.CustomerCode))
                    .GroupBy(b => b.CustomerCode.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        g => g.Key,
                        g =>
                        {
                            var ordered = g.OrderByDescending(x => x.BillDate).ToList();
                            return new
                            {
                                LastBillDate = ordered.First().BillDate,
                                SalesRep = ordered.Select(x => x.SalesRep?.Trim() ?? "").FirstOrDefault(r => !string.IsNullOrEmpty(r)) ?? "",
                                Province = ordered.Select(x => x.Province?.Trim() ?? "").FirstOrDefault(p => !string.IsNullOrEmpty(p)) ?? "",
                                District = ordered.Select(x => x.District?.Trim() ?? "").FirstOrDefault(d => !string.IsNullOrEmpty(d)) ?? "",
                                Phone = ordered.Select(x => x.Phone?.Trim() ?? "").FirstOrDefault(p => !string.IsNullOrEmpty(p)) ?? ""
                            };
                        },
                        StringComparer.OrdinalIgnoreCase);

                var latestBillByName = billRows
                    .Where(b => !string.IsNullOrWhiteSpace(b.CustomerName))
                    .GroupBy(b => b.CustomerName.Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        g => g.Key,
                        g =>
                        {
                            var ordered = g.OrderByDescending(x => x.BillDate).ToList();
                            return new
                            {
                                LastBillDate = ordered.First().BillDate,
                                SalesRep = ordered.Select(x => x.SalesRep?.Trim() ?? "").FirstOrDefault(r => !string.IsNullOrEmpty(r)) ?? "",
                                Province = ordered.Select(x => x.Province?.Trim() ?? "").FirstOrDefault(p => !string.IsNullOrEmpty(p)) ?? "",
                                District = ordered.Select(x => x.District?.Trim() ?? "").FirstOrDefault(d => !string.IsNullOrEmpty(d)) ?? "",
                                Phone = ordered.Select(x => x.Phone?.Trim() ?? "").FirstOrDefault(p => !string.IsNullOrEmpty(p)) ?? ""
                            };
                        },
                        StringComparer.OrdinalIgnoreCase);

                // ดึงยอดลูกหนี้ค้างชำระ + ข้อมูลสำรองจาก OutstandingDebts
                var debtRows = await _db.OutstandingDebts
                    .AsNoTracking()
                    .Where(d => d.Status != DebtStatus.Cancelled && !string.IsNullOrEmpty(d.CustomerCode))
                    .Select(d => new
                    {
                        d.CustomerCode,
                        d.BillDate,
                        d.SalesRep,
                        d.Province,
                        d.District,
                        d.RemainingAmount,
                        d.Status
                    })
                    .ToListAsync();

                var debtSummaryByCust = debtRows
                    .GroupBy(d => (d.CustomerCode ?? "").Trim(), StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        g => g.Key,
                        g =>
                        {
                            var ordered = g.OrderByDescending(x => x.BillDate).ToList();
                            var unpaid = ordered.Where(d => d.RemainingAmount > 0 &&
                                d.Status != DebtStatus.PaidTransfer &&
                                d.Status != DebtStatus.PaidCash &&
                                d.Status != DebtStatus.PaidCheck).ToList();
                            return new
                            {
                                TotalRemaining = unpaid.Sum(x => x.RemainingAmount),
                                BillCount = unpaid.Count,
                                SalesRep = ordered.Select(x => x.SalesRep?.Trim() ?? "").FirstOrDefault(r => !string.IsNullOrEmpty(r)) ?? "",
                                Province = ordered.Select(x => x.Province?.Trim() ?? "").FirstOrDefault(p => !string.IsNullOrEmpty(p)) ?? "",
                                District = ordered.Select(x => x.District?.Trim() ?? "").FirstOrDefault(d => !string.IsNullOrEmpty(d)) ?? ""
                            };
                        },
                        StringComparer.OrdinalIgnoreCase);

                var result = new List<CustomerListItem>(customers.Count);
                foreach (var c in customers)
                {
                    if (!IsValidCustomerRecord(c.CustomerCode, c.Name, c.TaxId))
                        continue;

                    string code = (c.CustomerCode ?? "").Trim();
                    string custName = (c.Name ?? "").Trim();
                    if (!latestBillByCust.TryGetValue(code, out var billInfo) && !string.IsNullOrEmpty(custName))
                    {
                        latestBillByName.TryGetValue(custName, out billInfo);
                    }
                    debtSummaryByCust.TryGetValue(code, out var debtInfo);

                    string rep = !string.IsNullOrWhiteSpace(billInfo?.SalesRep)
                        ? billInfo.SalesRep
                        : (!string.IsNullOrWhiteSpace(c.SalesRep)
                            ? c.SalesRep.Trim()
                            : (debtInfo?.SalesRep ?? ""));

                    string prov = !string.IsNullOrWhiteSpace(c.Province)
                        ? c.Province.Trim()
                        : (!string.IsNullOrWhiteSpace(billInfo?.Province)
                            ? billInfo.Province
                            : (debtInfo?.Province ?? ""));

                    string dist = !string.IsNullOrWhiteSpace(c.District)
                        ? c.District.Trim()
                        : (!string.IsNullOrWhiteSpace(billInfo?.District)
                            ? billInfo.District
                            : (debtInfo?.District ?? ""));

                    if (string.IsNullOrWhiteSpace(prov) || string.IsNullOrWhiteSpace(dist))
                    {
                        var (extProv, extDist) = ExtractProvinceAndDistrictFromText(c.Address, c.DeliveryAddress, custName);
                        if (string.IsNullOrWhiteSpace(prov)) prov = extProv;
                        if (string.IsNullOrWhiteSpace(dist)) dist = extDist;
                    }

                    string cleanProv = RegionHelper.CleanProvinceName(prov);
                    if (string.IsNullOrWhiteSpace(cleanProv)) cleanProv = prov;

                    string phone = !string.IsNullOrWhiteSpace(c.Phone)
                        ? c.Phone.Trim()
                        : (billInfo?.Phone ?? "");

                    result.Add(new CustomerListItem
                    {
                        CustomerCode = code,
                        Name = (c.Name ?? "").Trim(),
                        TaxId = (c.TaxId ?? "").Trim(),
                        Branch = (c.Branch ?? "").Trim(),
                        Address = (c.Address ?? "").Trim(),
                        DeliveryAddress = (c.DeliveryAddress ?? "").Trim(),
                        District = dist,
                        Province = prov,
                        CleanProvince = cleanProv,
                        Phone = phone,
                        SalesRep = rep,
                        CleanSalesRep = SalesRepHelper.CleanThai(rep),
                        LastBillDate = billInfo?.LastBillDate,
                        OutstandingAmount = debtInfo?.TotalRemaining ?? 0m,
                        OutstandingBillCount = debtInfo?.BillCount ?? 0
                    });
                }

                return result
                    .OrderByDescending(x => x.LastBillDate.HasValue)
                    .ThenBy(x => string.IsNullOrEmpty(x.CleanProvince) ? 1 : 0)
                    .ThenBy(x => x.CleanProvince)
                    .ThenBy(x => x.Name)
                    .ToList();
            }) ?? new List<CustomerListItem>();
        }

        public async Task<CustomerQueryResult> QueryCustomersAsync(
            string? search = null,
            string? customerCode = null,
            string? customerName = null,
            string? region = null,
            List<string>? selectedProvinces = null,
            List<string>? selectedDistricts = null,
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

            var authorizedList = query.ToList();

            var availableProvinces = authorizedList
                .Select(c => c.CleanProvince)
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p)
                .ToList();

            var availableDistricts = authorizedList
                .Select(c => c.District)
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d)
                .ToList();

            var availableReps = authorizedList
                .Select(c => c.SalesRep)
                .Where(r => !string.IsNullOrWhiteSpace(r))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(r => r)
                .ToList();

            var availableRegions = new List<string>();
            if (!isRestricted || string.IsNullOrWhiteSpace(userAllowedRegion))
            {
                availableRegions = RegionHelper.GetRegions();
            }
            else
            {
                availableRegions = userAllowedRegion
                    .Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Trim())
                    .Where(r => !string.IsNullOrEmpty(r))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            IEnumerable<CustomerListItem> filtered = authorizedList;

            // 2. กรองตามภาค (Region)
            if (!string.IsNullOrWhiteSpace(region))
            {
                var regionProvs = RegionHelper.GetMatchingProvinces(region).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (regionProvs.Count > 0)
                {
                    filtered = filtered.Where(c =>
                        regionProvs.Contains(c.Province) ||
                        regionProvs.Contains(c.CleanProvince));
                }
            }

            // 3. กรองตามจังหวัดที่เลือก (รองรับเลือกหลายจังหวัดพร้อมกัน)
            if (selectedProvinces != null && selectedProvinces.Count > 0)
            {
                var expandedSelected = RegionHelper.ExpandProvinceVariants(selectedProvinces)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var p in selectedProvinces) expandedSelected.Add(p.Trim());

                filtered = filtered.Where(c =>
                    expandedSelected.Contains(c.Province) ||
                    expandedSelected.Contains(c.CleanProvince));
            }

            // 4. กรองตามเขต/อำเภอที่เลือก
            if (selectedDistricts != null && selectedDistricts.Count > 0)
            {
                var expandedDist = (RegionHelper.ExpandDistrictVariants(selectedDistricts) ?? new List<string>())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var d in selectedDistricts) expandedDist.Add(d.Trim());

                filtered = filtered.Where(c =>
                    !string.IsNullOrWhiteSpace(c.District) &&
                    expandedDist.Contains(c.District));
            }

            // 5. กรองตามผู้แทนขายที่เลือก (ใช้ร่วมกับ ภาค/จังหวัด/เขต ได้พร้อมกัน)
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

            // 6. กรองรหัสลูกค้าเฉพาะเจาะจง
            if (!string.IsNullOrWhiteSpace(customerCode))
            {
                var codeTerm = customerCode.Trim();
                filtered = filtered.Where(c =>
                    c.CustomerCode.Contains(codeTerm, StringComparison.OrdinalIgnoreCase));
            }

            // 7. กรองชื่อลูกค้าเฉพาะเจาะจง
            if (!string.IsNullOrWhiteSpace(customerName))
            {
                var nameTerm = customerName.Trim();
                filtered = filtered.Where(c =>
                    c.Name.Contains(nameTerm, StringComparison.OrdinalIgnoreCase));
            }

            // 8. ช่องค้นหาด่วน (รหัส, ชื่อ, TaxId, เบอร์โทร, เขต, จังหวัด)
            if (!string.IsNullOrWhiteSpace(search))
            {
                var term = search.Trim();
                filtered = filtered.Where(c =>
                    c.CustomerCode.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.TaxId.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.Phone.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.District.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.Province.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                    c.CleanProvince.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            var finalItems = filtered.ToList();

            return new CustomerQueryResult
            {
                Items = finalItems,
                TotalCount = finalItems.Count,
                AvailableRegions = availableRegions,
                AvailableProvinces = availableProvinces,
                AvailableDistricts = availableDistricts,
                AvailableSalesReps = availableReps
            };
        }
    }
}
