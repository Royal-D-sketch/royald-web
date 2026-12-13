using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using RoyalD.Web.Models;
using System.Text.RegularExpressions;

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
        private static readonly SemaphoreSlim _cacheLock = new(1, 1);
        public const string CacheKey = "all_customers_enriched_v8";

        private static string NormalizeCanonicalProvince(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            // ตัดอักขระควบคุม / Format (zero-width space \u200B, \uFEFF) / replacement char (\uFFFD)
            var sb = new System.Text.StringBuilder(raw.Length);
            foreach (char ch in raw.Normalize(System.Text.NormalizationForm.FormC))
            {
                var cat = char.GetUnicodeCategory(ch);
                if (!char.IsControl(ch) && cat != System.Globalization.UnicodeCategory.Format && ch != '\uFFFD' && ch != '\u00A0')
                    sb.Append(ch);
            }
            var s = sb.ToString().Trim();
            s = RegionHelper.CleanProvinceName(s).Trim();
            if (string.IsNullOrEmpty(s)) return "";

            if (s.Equals("กรุงเทพฯ", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("กรุงเทพ", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("กทม", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("กทม.", StringComparison.OrdinalIgnoreCase) ||
                s.Equals("bangkok", StringComparison.OrdinalIgnoreCase) ||
                s.StartsWith("กรุงเทพมหานคร", StringComparison.OrdinalIgnoreCase))
            {
                return "กรุงเทพมหานคร";
            }
            if (s.Equals("อยุธยา", StringComparison.OrdinalIgnoreCase))
                return "พระนครศรีอยุธยา";
            if (s.Equals("บุรีย์รัมย์", StringComparison.OrdinalIgnoreCase))
                return "บุรีรัมย์";

            return s;
        }

        private static bool IsModernTradeCustomer(CustomerListItem c)
        {
            if (c.CustomerCode == "103166") return false;
            var name = c.Name ?? "";
            if (name.Contains("สาลี่สุพรรณ") || name.Contains("คุณเอกชัย") || name.Contains("ยากาแร็ต") ||
                name.Contains("คลองสี่วา") || name.Contains("เอกชัยกอล์ฟ") || name.Contains("เพียวเคมม์") ||
                name.Contains("ปรีชา  วิลล่า") || name.Contains("มหาชัยวิลล่า") || name.Contains("ท็อป ไฮเทค") ||
                name.Contains("ท็อป พาร์ทเนอร์") || name.Contains("วินนิ่ง"))
                return false;

            var rep = c.SalesRep ?? "";
            if (rep.Contains("วันวิสา") || rep.Contains("ตันหยง") || rep.Contains("ณัฐกุล") ||
                rep.Contains("อิทธิพัท") || rep.Contains("ธนดล"))
                return true;

            if (DashboardService.ModernTradeCodes.Contains(c.CustomerCode))
                return true;

            string[] mtKeywords = {
                "แมสมาร์เกตติ้ง", "แมสมาร์เก็ตติ้ง", "แมสมาร์ติ้ง", "mass marketing",
                "ซีพี แอ็กซ์ตร้า", "ซีพี แอ๊กซ์ตร้า", "สยามแม็คโคร", "สยาม แม็คโคร", "แม็คโคร",
                "ซีพี ออลล์", "ซีพีออลล์", "เซ็นทรัล ฟู้ด", "บิ๊กซี", "big c",
                "สุวรรณชาด", "ปตท. บริหารธุรกิจค้าปลีก", "ปิโตรเลียมไทยคอร์ปอเรชั่น",
                "พี แอนด์ เอฟ อินทิเกรท", "อิออน (ไทยแลนด์)", "ซี.เจ.เอ็กซ์เพรส", "ซี.เจ. เอ็กซ์เพรส",
                "ฟู้ดแลนด์", "ฮาร์เบอร์ แลนด์", "ฮาร์เบอร์แลนด์", "บู๊ทส์ รีเทล",
                "เดอะมอลล์ กรุ๊ป", "วิลล่า มาร์เก็ท", "สห ลอว์สัน", "เซ็นทรัล วัตสัน",
                "ซูรูฮะ (ประเทศไทย)", "ฟาร์มาฮอฟ", "ฟาร์มมาฮอฟ", "pharmahof",
                "ไทยฟู้ดส์", "ไทย ฟู้ดส์", "ฟาสซิโน", "ใบเมี่ยง"
            };
            return mtKeywords.Any(k => name.Contains(k, StringComparison.OrdinalIgnoreCase));
        }

        // Pre-computed O(1) lookup tables (built once at startup)
        private static readonly Dictionary<string, string> _districtToProvinceMap;
        private static readonly HashSet<string> _validDistrictSet;
        private static readonly HashSet<string> _validProvinceSet;
        private static readonly Regex _ampRegex = new(@"(?:อ\.|อำเภอ|เขต)\s*([ก-๙\-]+)", RegexOptions.Compiled);
        private static readonly Regex _provRegex = new(@"(?:จ\.|จังหวัด)\s*([ก-๙]+)", RegexOptions.Compiled);
        private static readonly Regex _timeOnlyRegex = new(@"^\d{1,2}:\d{2}(:\d{2})?$", RegexOptions.Compiled);

        static CustomerService()
        {
            _validProvinceSet = new HashSet<string>(RegionHelper.AllThailandProvinces, StringComparer.OrdinalIgnoreCase);
            _districtToProvinceMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            _validDistrictSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in ThailandDistrictData.All)
            {
                foreach (var d in kv.Value)
                {
                    _validDistrictSet.Add(d);
                    if (!d.StartsWith("เมือง") && !_districtToProvinceMap.ContainsKey(d))
                    {
                        _districtToProvinceMap[d] = kv.Key;
                    }
                }
            }
        }

        private static string NormalizeCanonicalDistrict(string? raw, string cleanProvince)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            var sb = new System.Text.StringBuilder(raw.Length);
            foreach (char ch in raw.Normalize(System.Text.NormalizationForm.FormC))
            {
                var cat = char.GetUnicodeCategory(ch);
                if (!char.IsControl(ch) && cat != System.Globalization.UnicodeCategory.Format && ch != '\uFFFD' && ch != '\u00A0')
                    sb.Append(ch);
            }
            var s = sb.ToString().Trim();
            if (s.StartsWith("อำเภอ", StringComparison.OrdinalIgnoreCase)) s = s.Substring(5).Trim();
            else if (s.StartsWith("อ.", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2).Trim();
            else if (s.StartsWith("เขต", StringComparison.OrdinalIgnoreCase)) s = s.Substring(3).Trim();

            if (s == "เมือง" && !string.IsNullOrWhiteSpace(cleanProvince))
            {
                var mueang = "เมือง" + cleanProvince;
                if (_validDistrictSet.Contains(mueang)) return mueang;
            }

            return _validDistrictSet.Contains(s) ? s : "";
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

            if (_timeOnlyRegex.IsMatch(n))
                return false;

            return true;
        }

        public static (string Province, string District) ExtractProvinceAndDistrictFromText(string? address, string? deliveryAddress, string? name)
        {
            string addr = address ?? "";
            if (string.IsNullOrWhiteSpace(addr)) addr = deliveryAddress ?? "";
            if (string.IsNullOrWhiteSpace(addr) && string.IsNullOrWhiteSpace(name)) return ("", "");

            string foundProv = "";
            string foundDist = "";

            // 1. O(1) extract จ.<จังหวัด>
            var pm = _provRegex.Match(addr);
            if (pm.Success)
            {
                var pCandidate = RegionHelper.CleanProvinceName(pm.Groups[1].Value.Trim());
                if (!string.IsNullOrEmpty(pCandidate))
                    foundProv = pCandidate;
            }

            // 2. O(1) extract อ./อำเภอ/เขต <ชื่อ>
            var am = _ampRegex.Match(addr);
            if (am.Success)
            {
                var dCandidate = am.Groups[1].Value.Trim();
                if (!string.IsNullOrEmpty(dCandidate))
                {
                    foundDist = dCandidate;
                    if (string.IsNullOrEmpty(foundProv) && _districtToProvinceMap.TryGetValue(dCandidate, out var mappedProv))
                    {
                        foundProv = mappedProv;
                    }
                }
            }

            // 3. Quick check for Bangkok (แขวง/กทม/กรุงเทพ) or อยุธยา
            if (string.IsNullOrEmpty(foundProv))
            {
                if (addr.Contains("อยุธยา", StringComparison.Ordinal))
                    foundProv = "พระนครศรีอยุธยา";
                else if (addr.Contains("กรุงเทพ", StringComparison.Ordinal) || addr.Contains("กทม", StringComparison.Ordinal) || addr.Contains("แขวง", StringComparison.Ordinal))
                    foundProv = "กรุงเทพมหานคร";
            }

            // 4. Fallback: check 77 province names in Address/Name only if still empty
            if (string.IsNullOrEmpty(foundProv))
            {
                foreach (var prov in RegionHelper.AllThailandProvinces)
                {
                    if (addr.Contains(prov, StringComparison.Ordinal) || (!string.IsNullOrEmpty(name) && name.Contains(prov, StringComparison.Ordinal)))
                    {
                        foundProv = prov;
                        break;
                    }
                }
            }

            return (foundProv, foundDist);
        }

        private class BillSummaryRow
        {
            public string CustomerCode { get; set; } = "";
            public DateTime LastBillDate { get; set; }
            public string SalesRep { get; set; } = "";
            public string Province { get; set; } = "";
            public string District { get; set; } = "";
            public string Phone { get; set; } = "";
        }

        private class DebtSummaryRow
        {
            public string CustomerCode { get; set; } = "";
            public decimal TotalRemaining { get; set; }
            public int BillCount { get; set; }
        }

        public async Task<List<CustomerListItem>> GetAllEnrichedCustomersAsync()
        {
            if (_cache.TryGetValue(CacheKey, out List<CustomerListItem>? cached) && cached != null)
            {
                return cached;
            }

            await _cacheLock.WaitAsync();
            try
            {
                if (_cache.TryGetValue(CacheKey, out cached) && cached != null)
                {
                    return cached;
                }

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

                var latestBillByCust = new Dictionary<string, BillSummaryRow>(StringComparer.OrdinalIgnoreCase);
                var debtSummaryByCust = new Dictionary<string, DebtSummaryRow>(StringComparer.OrdinalIgnoreCase);

                if (_db.Database.IsNpgsql())
                {
                    // PostgreSQL: ใช้ DISTINCT ON และ GROUP BY ใน SQL ผ่าน DbCommand (เร็วมาก <200ms)
                    var conn = _db.Database.GetDbConnection();
                    if (conn.State != System.Data.ConnectionState.Open)
                        await conn.OpenAsync();

                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"
                            SELECT DISTINCT ON (""CustomerCode"")
                                ""CustomerCode"",
                                ""BillDate"",
                                COALESCE(""SalesRep"", ''),
                                COALESCE(""Province"", ''),
                                COALESCE(""District"", ''),
                                COALESCE(""Phone"", '')
                            FROM ""SalesBills""
                            WHERE NOT ""IsCancelled"" AND ""CustomerCode"" IS NOT NULL AND ""CustomerCode"" != ''
                            ORDER BY ""CustomerCode"", ""BillDate"" DESC";
                        using var reader = await cmd.ExecuteReaderAsync();
                        while (await reader.ReadAsync())
                        {
                            var code = (reader.IsDBNull(0) ? "" : reader.GetString(0)).Trim();
                            if (string.IsNullOrEmpty(code)) continue;
                            latestBillByCust[code] = new BillSummaryRow
                            {
                                CustomerCode = code,
                                LastBillDate = reader.IsDBNull(1) ? DateTime.MinValue : reader.GetDateTime(1),
                                SalesRep = reader.IsDBNull(2) ? "" : reader.GetString(2),
                                Province = reader.IsDBNull(3) ? "" : reader.GetString(3),
                                District = reader.IsDBNull(4) ? "" : reader.GetString(4),
                                Phone = reader.IsDBNull(5) ? "" : reader.GetString(5)
                            };
                        }
                    }

                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = @"
                            SELECT
                                ""CustomerCode"",
                                COALESCE(SUM(""RemainingAmount""), 0),
                                COUNT(*)::int
                            FROM ""OutstandingDebts""
                            WHERE ""Status"" != 14
                              AND ""RemainingAmount"" > 0
                              AND ""Status"" NOT IN (1, 2, 3)
                              AND ""CustomerCode"" IS NOT NULL AND ""CustomerCode"" != ''
                            GROUP BY ""CustomerCode""";
                        using var reader = await cmd.ExecuteReaderAsync();
                        while (await reader.ReadAsync())
                        {
                            var code = (reader.IsDBNull(0) ? "" : reader.GetString(0)).Trim();
                            if (string.IsNullOrEmpty(code)) continue;
                            debtSummaryByCust[code] = new DebtSummaryRow
                            {
                                CustomerCode = code,
                                TotalRemaining = reader.IsDBNull(1) ? 0m : reader.GetDecimal(1),
                                BillCount = reader.IsDBNull(2) ? 0 : reader.GetInt32(2)
                            };
                        }
                    }
                }
                else
                {
                    // SQLite fallback
                    var cutoff = DateTime.Today.AddYears(-2);
                    var billRows = await _db.SalesBills
                        .AsNoTracking()
                        .Where(b => !b.IsCancelled && b.BillDate >= cutoff && !string.IsNullOrEmpty(b.CustomerCode))
                        .Select(b => new { b.CustomerCode, b.BillDate, b.SalesRep, b.Province, b.District, b.Phone })
                        .ToListAsync();

                    foreach (var g in billRows.GroupBy(b => b.CustomerCode.Trim(), StringComparer.OrdinalIgnoreCase))
                    {
                        var first = g.OrderByDescending(x => x.BillDate).First();
                        latestBillByCust[g.Key] = new BillSummaryRow
                        {
                            CustomerCode = g.Key,
                            LastBillDate = first.BillDate,
                            SalesRep = first.SalesRep?.Trim() ?? "",
                            Province = first.Province?.Trim() ?? "",
                            District = first.District?.Trim() ?? "",
                            Phone = first.Phone?.Trim() ?? ""
                        };
                    }

                    var debtRows = await _db.OutstandingDebts
                        .AsNoTracking()
                        .Where(d => d.Status != DebtStatus.Cancelled && d.RemainingAmount > 0 &&
                                    d.Status != DebtStatus.PaidTransfer &&
                                    d.Status != DebtStatus.PaidCash &&
                                    d.Status != DebtStatus.PaidCheck &&
                                    !string.IsNullOrEmpty(d.CustomerCode))
                        .GroupBy(d => d.CustomerCode)
                        .Select(g => new DebtSummaryRow
                        {
                            CustomerCode = g.Key,
                            TotalRemaining = g.Sum(x => x.RemainingAmount),
                            BillCount = g.Count()
                        })
                        .ToListAsync();

                    foreach (var d in debtRows)
                    {
                        var k = d.CustomerCode.Trim();
                        if (!string.IsNullOrEmpty(k))
                            debtSummaryByCust[k] = d;
                    }
                }

                var result = new List<CustomerListItem>(customers.Count);
                foreach (var c in customers)
                {
                    if (!IsValidCustomerRecord(c.CustomerCode, c.Name, c.TaxId))
                        continue;

                    string code = (c.CustomerCode ?? "").Trim();
                    string custName = (c.Name ?? "").Trim();
                    latestBillByCust.TryGetValue(code, out var billInfo);
                    debtSummaryByCust.TryGetValue(code, out var debtInfo);

                    string rep = !string.IsNullOrWhiteSpace(billInfo?.SalesRep)
                        ? billInfo.SalesRep.Trim()
                        : (c.SalesRep ?? "").Trim();

                    string prov = !string.IsNullOrWhiteSpace(c.Province)
                        ? c.Province.Trim()
                        : (billInfo?.Province ?? "").Trim();

                    string dist = !string.IsNullOrWhiteSpace(c.District)
                        ? c.District.Trim()
                        : (billInfo?.District ?? "").Trim();

                    if (string.IsNullOrWhiteSpace(prov) || string.IsNullOrWhiteSpace(dist))
                    {
                        var (extProv, extDist) = ExtractProvinceAndDistrictFromText(c.Address, c.DeliveryAddress, custName);
                        if (string.IsNullOrWhiteSpace(prov)) prov = extProv;
                        if (string.IsNullOrWhiteSpace(dist)) dist = extDist;
                    }

                    string cleanProv = NormalizeCanonicalProvince(prov);
                    dist = NormalizeCanonicalDistrict(dist, cleanProv);

                    string phone = !string.IsNullOrWhiteSpace(c.Phone)
                        ? c.Phone.Trim()
                        : (billInfo?.Phone ?? "").Trim();

                    result.Add(new CustomerListItem
                    {
                        CustomerCode = code,
                        Name = custName,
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

                var ordered = result
                    .OrderByDescending(x => x.LastBillDate.HasValue)
                    .ThenBy(x => string.IsNullOrEmpty(x.CleanProvince) ? 1 : 0)
                    .ThenBy(x => x.CleanProvince)
                    .ThenBy(x => x.Name)
                    .ToList();

                _cache.Set(CacheKey, ordered, TimeSpan.FromMinutes(30));
                return ordered;
            }
            finally
            {
                _cacheLock.Release();
            }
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
                .Where(p => !string.IsNullOrWhiteSpace(p) && _validProvinceSet.Contains(p))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(p => p)
                .ToList();

            var availableDistricts = authorizedList
                .Select(c => c.District)
                .Where(d => !string.IsNullOrWhiteSpace(d) && _validDistrictSet.Contains(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(d => d)
                .ToList();

            var availableReps = authorizedList
                .Select(c => c.SalesRep)
                .Where(r => !string.IsNullOrWhiteSpace(r) && r.Trim().Length >= 2 && !r.Contains("<<"))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(r => r)
                .ToList();

            var availableRegions = (!isRestricted || string.IsNullOrWhiteSpace(userAllowedRegion))
                ? RegionHelper.GetRegions()
                    .Where(r => !r.Equals("กรุงเทพ, นนทบุรี, สมุทรปราการ", StringComparison.OrdinalIgnoreCase) &&
                                !r.Equals("ต่างจังหวัด", StringComparison.OrdinalIgnoreCase))
                    .ToList()
                : userAllowedRegion.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(r => r.Trim())
                    .Where(r => !string.IsNullOrEmpty(r) &&
                                !r.Equals("กรุงเทพ, นนทบุรี, สมุทรปราการ", StringComparison.OrdinalIgnoreCase) &&
                                !r.Equals("ต่างจังหวัด", StringComparison.OrdinalIgnoreCase))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();

            IEnumerable<CustomerListItem> filtered = authorizedList;

            if (!string.IsNullOrWhiteSpace(region))
            {
                if (region.Equals("ออนไลน์", StringComparison.OrdinalIgnoreCase))
                {
                    filtered = filtered.Where(c => RegionHelper.IsOnlineSalesRep(c.SalesRep));
                }
                else if (region.Equals("โมเดิร์นเทรด", StringComparison.OrdinalIgnoreCase))
                {
                    filtered = filtered.Where(IsModernTradeCustomer);
                }
                else
                {
                    var regionProvs = RegionHelper.GetMatchingProvinces(region).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    if (regionProvs.Count > 0)
                    {
                        filtered = filtered.Where(c =>
                            regionProvs.Contains(c.Province) ||
                            regionProvs.Contains(c.CleanProvince));
                    }
                }
            }

            if (selectedProvinces != null && selectedProvinces.Count > 0)
            {
                var expandedSelected = RegionHelper.ExpandProvinceVariants(selectedProvinces)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var p in selectedProvinces) expandedSelected.Add(p.Trim());

                filtered = filtered.Where(c =>
                    expandedSelected.Contains(c.Province) ||
                    expandedSelected.Contains(c.CleanProvince));
            }

            if (selectedDistricts != null && selectedDistricts.Count > 0)
            {
                var expandedDist = (RegionHelper.ExpandDistrictVariants(selectedDistricts) ?? new List<string>())
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                foreach (var d in selectedDistricts) expandedDist.Add(d.Trim());

                filtered = filtered.Where(c =>
                    !string.IsNullOrWhiteSpace(c.District) &&
                    expandedDist.Contains(c.District));
            }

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

            if (!string.IsNullOrWhiteSpace(customerCode))
            {
                var codeTerm = customerCode.Trim();
                filtered = filtered.Where(c =>
                    c.CustomerCode.Contains(codeTerm, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(customerName))
            {
                var nameTerm = customerName.Trim();
                filtered = filtered.Where(c =>
                    c.Name.Contains(nameTerm, StringComparison.OrdinalIgnoreCase));
            }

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
