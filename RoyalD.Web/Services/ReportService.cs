using Microsoft.Extensions.Caching.Memory;
using RoyalD.Web.Models;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using System.Drawing;
using System.Collections.Generic;
using System.Linq;

namespace RoyalD.Web.Services
{
    public class SalesReportData
    {
        public string SalesRep { get; set; } = string.Empty;
        public decimal TotalSales { get; set; }
        public decimal TotalCollected { get; set; }
        public decimal Outstanding { get; set; }
    }

    public class MonthlySummaryItem
    {
        public string MonthKey { get; set; } = string.Empty; // e.g. "2026-01"
        public string MonthNameThai { get; set; } = string.Empty; // e.g. "ม.ค. 69"
        public decimal BroughtForward { get; set; } // ลูกหนี้ยกมา (ต้นงวด)
        public decimal TotalSales { get; set; } // ยอดขายระหว่างเดือน
        public decimal TotalResponsible => BroughtForward + TotalSales; // รวมฐานหนี้ที่ต้องรับผิดชอบ (ยกมา + ขายใหม่)
        public decimal TotalCollected { get; set; } // ยอดเก็บได้
        public decimal Outstanding { get; set; } // หนี้คงค้างปลายงวด
        public int Overdue120Count { get; set; }
        public decimal CollectionRate => TotalSales > 0 ? Math.Round(TotalCollected / TotalSales * 100m, 1) : 0m;
        public decimal CollectionRateOnBase => TotalResponsible > 0 ? Math.Round(TotalCollected / TotalResponsible * 100m, 1) : 0m; // % ประสิทธิภาพจัดเก็บจริงเทียบฐานหนี้
    }

    public class SalesRepPivotRow
    {
        public string SalesRep { get; set; } = string.Empty;
        public List<MonthlySummaryItem> MonthlyData { get; set; } = new();
        public decimal InitialBroughtForward => MonthlyData.FirstOrDefault()?.BroughtForward ?? 0m;
        public decimal TotalSales => MonthlyData.Sum(m => m.TotalSales);
        public decimal TotalResponsible => InitialBroughtForward + TotalSales;
        public decimal TotalCollected => MonthlyData.Sum(m => m.TotalCollected);
        public decimal TotalOutstanding => MonthlyData.LastOrDefault()?.Outstanding ?? MonthlyData.Sum(m => m.Outstanding);
        public decimal OverallCollectionRate => TotalSales > 0 ? Math.Round(TotalCollected / TotalSales * 100m, 1) : 0m;
        public decimal OverallCollectionRateOnBase => TotalResponsible > 0 ? Math.Round(TotalCollected / TotalResponsible * 100m, 1) : 0m;
        public int TotalOverdue120 => MonthlyData.Sum(m => m.Overdue120Count);
    }

    public class SalesSummaryMatrixViewModel
    {
        public List<string> Months { get; set; } = new();
        public List<string> MonthKeys { get; set; } = new();
        public List<SalesRepPivotRow> RepRows { get; set; } = new();
        public SalesRepPivotRow TotalCompany { get; set; } = new();
        public SalesRepMonthlyReport OverallCompany { get; set; } = new();
    }

    public class SalesRepMonthlyReport
    {
        public string SalesRep { get; set; } = string.Empty;
        
        // Mode 1: Calendar Month Cycle (1st - 30/31st)
        public List<MonthlySummaryItem> MonthlyData { get; set; } = new();
        public decimal InitialBroughtForward => MonthlyData.FirstOrDefault()?.BroughtForward ?? 0m;
        public decimal TotalSales => MonthlyData.Sum(m => m.TotalSales);
        public decimal TotalResponsible => InitialBroughtForward + TotalSales;
        public decimal TotalCollected => MonthlyData.Sum(m => m.TotalCollected);
        public decimal TotalOutstanding => MonthlyData.LastOrDefault()?.Outstanding ?? MonthlyData.Sum(m => m.Outstanding);
        public decimal OverallCollectionRate => TotalSales > 0 ? Math.Round(TotalCollected / TotalSales * 100m, 1) : 0m;
        public decimal OverallCollectionRateOnBase => TotalResponsible > 0 ? Math.Round(TotalCollected / TotalResponsible * 100m, 1) : 0m;
        public int TotalOverdue120 => MonthlyData.Sum(m => m.Overdue120Count);

        // Mode 2: Sales 25th Cut-off Cycle (26th prev month - 25th curr month)
        public List<MonthlySummaryItem> MonthlyData25 { get; set; } = new();
        public decimal InitialBroughtForward25 => MonthlyData25.FirstOrDefault()?.BroughtForward ?? 0m;
        public decimal TotalSales25 => MonthlyData25.Sum(m => m.TotalSales);
        public decimal TotalResponsible25 => InitialBroughtForward25 + TotalSales25;
        public decimal TotalCollected25 => MonthlyData25.Sum(m => m.TotalCollected);
        public decimal TotalOutstanding25 => MonthlyData25.LastOrDefault()?.Outstanding ?? MonthlyData25.Sum(m => m.Outstanding);
        public decimal OverallCollectionRate25 => TotalSales25 > 0 ? Math.Round(TotalCollected25 / TotalSales25 * 100m, 1) : 0m;
        public decimal OverallCollectionRateOnBase25 => TotalResponsible25 > 0 ? Math.Round(TotalCollected25 / TotalResponsible25 * 100m, 1) : 0m;
        public int TotalOverdue120_25 => MonthlyData25.Sum(m => m.Overdue120Count);
    }

    public class SalesRepCustomRangeItem
    {
        public string SalesRep { get; set; } = string.Empty;
        public decimal BroughtForward { get; set; }
        public decimal Sales { get; set; }
        public decimal TotalResponsible => BroughtForward + Sales;
        public decimal Collected { get; set; }
        public decimal Outstanding { get; set; }
        public decimal CollectionRate => TotalResponsible > 0 ? Math.Round(Collected / TotalResponsible * 100m, 1) : 0m;
    }

    public class AnnualPerformanceViewModel
    {
        public List<string> Months { get; set; } = new();
        public List<string> MonthKeys { get; set; } = new();
        public SalesRepMonthlyReport OverallCompany { get; set; } = new();
        public List<SalesRepMonthlyReport> RepReports { get; set; } = new();
    }

    public class ProductMovementGroup
    {
        public string ProductCode { get; set; } = string.Empty;
        public string ProductName { get; set; } = string.Empty;
        public decimal Price { get; set; }
        public string Unit { get; set; } = string.Empty;
        public decimal TotalQty { get; set; }
        public decimal AvgPrice => TotalQty > 0 ? Math.Round(TotalAmount / TotalQty, 2) : 0m;
        public decimal TotalAmount { get; set; }
        public decimal DeliveringQty { get; set; }
        public decimal DeliveringAmount { get; set; }
        public decimal NetQty => TotalQty - DeliveringQty;
        public decimal NetAmount => TotalAmount - DeliveringAmount;
        public bool HasDelivering => DeliveringQty > 0;
        public bool IsAllDelivering => TotalQty > 0 && DeliveringQty >= TotalQty;
    }

    public class RepMonthlyProductMovement
    {
        public string MonthKey { get; set; } = string.Empty;
        public string MonthNameThai { get; set; } = string.Empty;
        public List<ProductMovementGroup> Products { get; set; } = new();
        public decimal MonthGrossAmount => Products.Sum(p => p.TotalAmount);
        public decimal MonthDeliveringDeduction => Products.Sum(p => p.DeliveringAmount);
        public decimal MonthNetAmount => Products.Sum(p => p.NetAmount);
        public decimal MonthNetQty => Products.Sum(p => p.NetQty);
    }

    public class SalesRepProductReport
    {
        public string SalesRep { get; set; } = string.Empty;
        public List<RepMonthlyProductMovement> MonthlyMovements { get; set; } = new();
        public decimal TotalGrossSales => MonthlyMovements.Sum(m => m.MonthGrossAmount);
        public decimal TotalDeliveringDeduction => MonthlyMovements.Sum(m => m.MonthDeliveringDeduction);
        public decimal TotalNetSales => MonthlyMovements.Sum(m => m.MonthNetAmount);
        public decimal TotalNetQty => MonthlyMovements.Sum(m => m.MonthNetQty);
    }

    public class ProductDetailsReportViewModel
    {
        public List<string> Months { get; set; } = new();
        public List<string> MonthKeys { get; set; } = new();
        public List<string> SalesReps { get; set; } = new();
        public string? SelectedSalesRep { get; set; }
        public string? SelectedMonth { get; set; }
        public string SelectedMonth25 { get; set; } = "";
        public List<Month25Option> AvailableMonths25 { get; set; } = new();
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int? Credit { get; set; }
        public bool IsRestrictedRep { get; set; }
        public List<SalesRepProductReport> RepReports { get; set; } = new();
    }

    public class ReportService
    {
        private readonly AppDbContext _db;

        private readonly Microsoft.Extensions.Caching.Memory.IMemoryCache? _cache;

        public ReportService(AppDbContext db, Microsoft.Extensions.Caching.Memory.IMemoryCache? cache = null)
        {
            _db = db;
            _cache = cache;
        }
        public AppDbContext Db => _db;

        private static readonly Dictionary<string, string> StandardMonthsMap = new()
        {
            ["2026-01"] = "ม.ค. 69",
            ["2026-02"] = "ก.พ. 69",
            ["2026-03"] = "มี.ค. 69",
            ["2026-04"] = "เม.ย. 69",
            ["2026-05"] = "พ.ค. 69",
            ["2026-06"] = "มิ.ย. 69",
            ["2026-07"] = "ก.ค. 69",
            ["2026-08"] = "ส.ค. 69",
            ["2026-09"] = "ก.ย. 69",
            ["2026-10"] = "ต.ค. 69 (1-9 ต.ค.)"
        };

        // 1. Pivot Matrix Report (Summary)
        public async Task<SalesSummaryMatrixViewModel> GetSalesSummaryMatrixAsync()
        {
            var monthKeys = StandardMonthsMap.Keys.ToList();
            var monthLabels = StandardMonthsMap.Values.ToList();

            var bills = await _db.SalesBills
                .Where(b => !b.IsCancelled)
                .Select(b => new {
                    b.BillNo,
                    b.BillDate,
                    b.SourceMonth,
                    SalesRep = string.IsNullOrEmpty(b.SalesRep) ? "ไม่ระบุ" : b.SalesRep,
                    b.TotalAmount, b.IsFullyPaid, b.ReceiptDate
                }).ToListAsync();

            var today = DateTime.Today;
            var debts = await _db.OutstandingDebts.Select(d => new { d.Id, d.BillNo, d.OriginalAmount, d.RemainingAmount, d.DueDate, d.Status, d.ReceiptDate, SalesRep = string.IsNullOrEmpty(d.SalesRep) ? "ไม่ระบุ" : d.SalesRep }).ToListAsync();
            var payments = await _db.PaymentRecords.Select(p => new { p.OutstandingDebtId, p.PaidDate, p.PaidAmount }).ToListAsync();

            var debtDict = debts.GroupBy(d => d.BillNo).ToDictionary(g => g.Key, g => g.First());

            var allReps = bills.Select(b => b.SalesRep)
                .Where(r => !string.IsNullOrEmpty(r) && r != "ไม่ระบุ" && !SalesRepHelper.IsCode(r))
                .Distinct()
                .OrderBy(r => r)
                .ToList();

            List<MonthlySummaryItem> BuildMonthlyRollForward(string repName, bool isOverall)
            {
                var repBills = isOverall 
                    ? bills 
                    : bills.Where(x => x.SalesRep != null && x.SalesRep.Contains(repName.Trim())).ToList();
                var repDebts = isOverall 
                    ? debts 
                    : debts.Where(x => x.SalesRep != null && x.SalesRep.Contains(repName.Trim())).ToList();

                // 1. ยอดยกมาเริ่มต้นปี 2569 (หนี้ค้างจากปีก่อนหน้า 2568 หรือเก่ากว่า ที่ยังไม่ได้ชำระก่อน 2026-01-01)
                decimal initBroughtForward = 0m;
                foreach (var b in repBills)
                {
                    if (b.BillDate < new DateTime(2026, 1, 1))
                    {
                        if (!b.IsFullyPaid || (b.ReceiptDate.HasValue && b.ReceiptDate.Value >= new DateTime(2026, 1, 1)))
                        {
                            initBroughtForward += (decimal)b.TotalAmount;
                        }
                    }
                }

                decimal currentBroughtForward = initBroughtForward;
                var list = new List<MonthlySummaryItem>();

                foreach (var mk in monthKeys)
                {
                    var mBills = repBills.Where(b => (b.SourceMonth == mk || b.BillDate.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) == mk)).ToList();
                    decimal mSales = mBills.Sum(b => (decimal)b.TotalAmount);
                    
                    int mkYear = int.Parse(mk.Substring(0, 4));
                    int mkMonth = int.Parse(mk.Substring(5, 2));

                    decimal mCollected = 0m;
                    var processedBillNos = new System.Collections.Generic.HashSet<string>();
                    foreach (var d in repDebts)
                    {
                        processedBillNos.Add(d.BillNo);
                        var dPayments = payments.Where(p => p.OutstandingDebtId == d.Id && 
                            (p.PaidDate.Year > 2500 ? p.PaidDate.Year - 543 : p.PaidDate.Year) == mkYear && p.PaidDate.Month == mkMonth).ToList();
                        
                        if (dPayments.Any())
                        {
                            mCollected += dPayments.Sum(p => p.PaidAmount);
                        }
                        else if (d.ReceiptDate.HasValue && 
                            (d.ReceiptDate.Value.Year > 2500 ? d.ReceiptDate.Value.Year - 543 : d.ReceiptDate.Value.Year) == mkYear && 
                            d.ReceiptDate.Value.Month == mkMonth)
                        {
                            mCollected += (d.OriginalAmount - d.RemainingAmount);
                        }
                    }

                    foreach (var b in repBills)
                    {
                        if (!processedBillNos.Contains(b.BillNo) && b.IsFullyPaid && b.ReceiptDate.HasValue)
                        {
                            int rYear = b.ReceiptDate.Value.Year > 2500 ? b.ReceiptDate.Value.Year - 543 : b.ReceiptDate.Value.Year;
                            if (rYear == mkYear && b.ReceiptDate.Value.Month == mkMonth)
                            {
                                mCollected += (decimal)b.TotalAmount;
                            }
                        }
                    }

                    decimal totalResponsible = currentBroughtForward + mSales;
                    decimal endingOutstanding = Math.Max(0m, totalResponsible - mCollected);

                    int mOverdue120 = 0;
                    foreach (var b in mBills)
                    {
                        if (debtDict.TryGetValue((string)b.BillNo, out var d))
                        {
                            if (d.RemainingAmount > 0 && (today - d.DueDate).TotalDays > 120)
                                mOverdue120++;
                        }
                    }

                    list.Add(new MonthlySummaryItem
                    {
                        MonthKey = mk,
                        MonthNameThai = StandardMonthsMap[mk],
                        BroughtForward = currentBroughtForward,
                        TotalSales = mSales,
                        TotalCollected = mCollected,
                        Outstanding = endingOutstanding,
                        Overdue120Count = mOverdue120
                    });

                    // ยกไปเป็นยอดยกมาของเดือนถัดไป
                    currentBroughtForward = endingOutstanding;
                }

                return list;
            }

            var vm = new SalesSummaryMatrixViewModel
            {
                MonthKeys = monthKeys,
                Months = monthLabels
            };

            foreach (var rep in allReps)
            {
                var row = new SalesRepPivotRow 
                { 
                    SalesRep = rep,
                    MonthlyData = BuildMonthlyRollForward(rep, false)
                };
                vm.RepRows.Add(row);
            }

            // Total Company row
            var totalMonthly = BuildMonthlyRollForward("", true);
            vm.TotalCompany = new SalesRepPivotRow 
            { 
                SalesRep = "รวมทั้งบริษัท (Total)",
                MonthlyData = totalMonthly
            };
            vm.OverallCompany = new SalesRepMonthlyReport 
            { 
                SalesRep = "ภาพรวมผู้แทนทุกคน",
                MonthlyData = totalMonthly
            };

            return vm;
        }

        // 2. Annual Performance Charts
        public async Task<AnnualPerformanceViewModel> GetAnnualPerformanceAsync()
        {
            var monthKeys = StandardMonthsMap.Keys.ToList();
            var monthLabels = StandardMonthsMap.Values.ToList();

            var bills = await _db.SalesBills
                .Where(b => !b.IsCancelled)
                .Select(b => new { 
                    b.BillNo, 
                    b.BillDate, 
                    b.SourceMonth,
                    SalesRep = string.IsNullOrEmpty(b.SalesRep) ? "ไม่ระบุ" : b.SalesRep, 
                    b.TotalAmount, b.IsFullyPaid, b.ReceiptDate 
                }).ToListAsync();

            var today = DateTime.Today;
            var debts = await _db.OutstandingDebts.Select(d => new { d.Id, d.BillNo, d.OriginalAmount, d.RemainingAmount, d.DueDate, d.Status, d.ReceiptDate, SalesRep = string.IsNullOrEmpty(d.SalesRep) ? "ไม่ระบุ" : d.SalesRep }).ToListAsync();
            var payments = await _db.PaymentRecords.Select(p => new { p.OutstandingDebtId, p.PaidDate, p.PaidAmount }).ToListAsync();

            var debtDict = debts.GroupBy(d => d.BillNo).ToDictionary(g => g.Key, g => g.First());

            var allReps = bills.Select(b => b.SalesRep)
                .Where(r => !string.IsNullOrEmpty(r) && r != "ไม่ระบุ" && !SalesRepHelper.IsCode(r))
                .Distinct()
                .OrderBy(r => r)
                .ToList();

            SalesRepMonthlyReport BuildReport(string repName, bool isOverall)
            {
                var rep = new SalesRepMonthlyReport { SalesRep = repName };
                var repBills = isOverall 
                    ? bills 
                    : bills.Where(x => x.SalesRep != null && x.SalesRep.Contains(repName.Trim())).ToList();
                var repDebts = isOverall 
                    ? debts 
                    : debts.Where(x => x.SalesRep != null && x.SalesRep.Contains(repName.Trim())).ToList();

                // 1. ยอดยกมาเริ่มต้นปี 2569 โหมดปฏิทิน (ก่อน 2026-01-01)
                decimal initBroughtForward = 0m;
                foreach (var b in repBills)
                {
                    if (b.BillDate < new DateTime(2026, 1, 1))
                    {
                        if (!b.IsFullyPaid || (b.ReceiptDate.HasValue && b.ReceiptDate.Value >= new DateTime(2026, 1, 1)))
                        {
                            initBroughtForward += (decimal)b.TotalAmount;
                        }
                    }
                }
                decimal currentBroughtForward = initBroughtForward;

                // 2. ยอดยกมาเริ่มต้นปี 2569 โหมดรอบฝ่ายขายตัด 25 (ก่อน 2025-12-26)
                DateTime cutoffInit25 = new DateTime(2025, 12, 26, 0, 0, 0);
                decimal initBroughtForward25 = 0m;
                foreach (var b in repBills)
                {
                    if (b.BillDate < cutoffInit25)
                    {
                        if (!b.IsFullyPaid || (b.ReceiptDate.HasValue && b.ReceiptDate.Value >= cutoffInit25))
                        {
                            initBroughtForward25 += (decimal)b.TotalAmount;
                        }
                    }
                }
                decimal currentBroughtForward25 = initBroughtForward25;

                foreach (var mk in monthKeys)
                {
                    int mkYear = int.Parse(mk.Substring(0, 4));
                    int mkMonth = int.Parse(mk.Substring(5, 2));

                    // Calendar cycle bills
                    var mBills = repBills.Where(b => (b.SourceMonth == mk || b.BillDate.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) == mk)).ToList();
                    decimal mSales = mBills.Sum(b => (decimal)b.TotalAmount);

                    // Sales 25 cycle dates (26th of prev month to 25th of curr month)
                    DateTime start25 = mkMonth == 1 
                        ? new DateTime(mkYear - 1, 12, 26, 0, 0, 0)
                        : new DateTime(mkYear, mkMonth - 1, 26, 0, 0, 0);
                    DateTime end25 = new DateTime(mkYear, mkMonth, 25, 23, 59, 59);

                    var mBills25 = repBills.Where(b => b.BillDate >= start25 && b.BillDate <= end25).ToList();
                    decimal mSales25 = mBills25.Sum(b => (decimal)b.TotalAmount);

                    // Monthly collected (Per calendar month as requested: "ส่วนยอดเก็บจะตัดเป็นเดือนๆ")
                    decimal mCollected = 0m;
                    var processedBillNos = new System.Collections.Generic.HashSet<string>();
                    foreach (var d in repDebts)
                    {
                        processedBillNos.Add(d.BillNo);
                        var dPayments = payments.Where(p => p.OutstandingDebtId == d.Id && 
                            (p.PaidDate.Year > 2500 ? p.PaidDate.Year - 543 : p.PaidDate.Year) == mkYear && p.PaidDate.Month == mkMonth).ToList();
                        
                        if (dPayments.Any())
                        {
                            mCollected += dPayments.Sum(p => p.PaidAmount);
                        }
                        else if (d.ReceiptDate.HasValue && 
                            (d.ReceiptDate.Value.Year > 2500 ? d.ReceiptDate.Value.Year - 543 : d.ReceiptDate.Value.Year) == mkYear && 
                            d.ReceiptDate.Value.Month == mkMonth)
                        {
                            mCollected += (d.OriginalAmount - d.RemainingAmount);
                        }
                    }

                    foreach (var b in repBills)
                    {
                        if (!processedBillNos.Contains(b.BillNo) && b.IsFullyPaid && b.ReceiptDate.HasValue)
                        {
                            int rYear = b.ReceiptDate.Value.Year > 2500 ? b.ReceiptDate.Value.Year - 543 : b.ReceiptDate.Value.Year;
                            if (rYear == mkYear && b.ReceiptDate.Value.Month == mkMonth)
                            {
                                mCollected += (decimal)b.TotalAmount;
                            }
                        }
                    }

                    // --- CALENDAR ITEM ---
                    decimal totalResponsible = currentBroughtForward + mSales;
                    decimal endingOutstanding = Math.Max(0m, totalResponsible - mCollected);

                    int mOverdue120 = 0;
                    foreach (var b in mBills)
                    {
                        if (debtDict.TryGetValue(b.BillNo, out var d))
                        {
                            if (d.RemainingAmount > 0 && (today - d.DueDate).TotalDays > 120)
                                mOverdue120++;
                        }
                    }

                    rep.MonthlyData.Add(new MonthlySummaryItem
                    {
                        MonthKey = mk,
                        MonthNameThai = StandardMonthsMap[mk],
                        BroughtForward = currentBroughtForward,
                        TotalSales = mSales,
                        TotalCollected = mCollected,
                        Outstanding = endingOutstanding,
                        Overdue120Count = mOverdue120
                    });
                    currentBroughtForward = endingOutstanding;

                    // --- SALES 25 ITEM ---
                    decimal totalResponsible25 = currentBroughtForward25 + mSales25;
                    decimal endingOutstanding25 = Math.Max(0m, totalResponsible25 - mCollected);

                    int mOverdue120_25 = 0;
                    foreach (var b in mBills25)
                    {
                        if (debtDict.TryGetValue(b.BillNo, out var d))
                        {
                            if (d.RemainingAmount > 0 && (today - d.DueDate).TotalDays > 120)
                                mOverdue120_25++;
                        }
                    }

                    rep.MonthlyData25.Add(new MonthlySummaryItem
                    {
                        MonthKey = mk,
                        MonthNameThai = StandardMonthsMap[mk],
                        BroughtForward = currentBroughtForward25,
                        TotalSales = mSales25,
                        TotalCollected = mCollected,
                        Outstanding = endingOutstanding25,
                        Overdue120Count = mOverdue120_25
                    });
                    currentBroughtForward25 = endingOutstanding25;
                }
                return rep;
            }

            var vm = new AnnualPerformanceViewModel
            {
                MonthKeys = monthKeys,
                Months = monthLabels,
                OverallCompany = BuildReport("ภาพรวมผู้แทนทุกคน", true)
            };

            foreach (var r in allReps)
            {
                vm.RepReports.Add(BuildReport(r, false));
            }

            return vm;
        }

        // 2.1 Custom Range Query (for arbitrary StartDate - EndDate)
        public async Task<List<SalesRepCustomRangeItem>> GetCustomRangeReportAsync(DateTime startDate, DateTime endDate)
        {
            DateTime start = startDate.Date;
            DateTime end = endDate.Date.AddDays(1).AddTicks(-1);

            var initBills = await _db.SalesBills
                .Where(b => !b.IsCancelled && b.BillDate < start)
                .Select(b => new {
                    b.BillNo,
                    b.BillDate,
                    SalesRep = string.IsNullOrEmpty(b.SalesRep) ? "ไม่ระบุ" : b.SalesRep,
                    b.TotalAmount,
                    b.IsFullyPaid,
                    b.ReceiptDate
                }).ToListAsync();

            var bills = await _db.SalesBills
                .Where(b => !b.IsCancelled && b.BillDate >= start && b.BillDate <= end)
                .Select(b => new {
                    b.BillNo,
                    b.BillDate,
                    SalesRep = string.IsNullOrEmpty(b.SalesRep) ? "ไม่ระบุ" : b.SalesRep,
                    b.TotalAmount,
                    b.IsFullyPaid,
                    b.ReceiptDate
                }).ToListAsync();

            var debts = await _db.OutstandingDebts
                .Select(d => new { d.Id, d.BillNo, d.OriginalAmount, d.RemainingAmount, d.DueDate, d.ReceiptDate, SalesRep = string.IsNullOrEmpty(d.SalesRep) ? "ไม่ระบุ" : d.SalesRep })
                .ToListAsync();

            var payments = await _db.PaymentRecords
                .Where(p => p.PaidDate >= start && p.PaidDate <= end)
                .Select(p => new { p.OutstandingDebtId, p.PaidDate, p.PaidAmount })
                .ToListAsync();

            var allReps = await _db.SalesBills
                .Where(b => !string.IsNullOrEmpty(b.SalesRep))
                .Select(b => b.SalesRep)
                .Distinct()
                .OrderBy(r => r)
                .ToListAsync();
            allReps = allReps.Where(r => !SalesRepHelper.IsCode(r)).ToList();

            var result = new List<SalesRepCustomRangeItem>();

            foreach (var rep in allReps)
            {
                var rInitBills = initBills.Where(b => b.SalesRep != null && b.SalesRep.Contains(rep.Trim())).ToList();
                decimal bf = 0m;
                foreach (var b in rInitBills)
                {
                    if (!b.IsFullyPaid || (b.ReceiptDate.HasValue && b.ReceiptDate.Value >= start))
                    {
                        bf += (decimal)b.TotalAmount;
                    }
                }

                var rBills = bills.Where(b => b.SalesRep != null && b.SalesRep.Contains(rep.Trim())).ToList();
                var rDebts = debts.Where(d => d.SalesRep != null && d.SalesRep.Contains(rep.Trim())).ToList();

                decimal sales = rBills.Sum(b => (decimal)b.TotalAmount);
                decimal collected = 0m;
                var processedBillNos = new HashSet<string>();

                foreach (var d in rDebts)
                {
                    processedBillNos.Add(d.BillNo);
                    var dPay = payments.Where(p => p.OutstandingDebtId == d.Id).ToList();
                    if (dPay.Any())
                    {
                        collected += dPay.Sum(p => p.PaidAmount);
                    }
                    else if (d.ReceiptDate.HasValue && d.ReceiptDate.Value >= start && d.ReceiptDate.Value <= end)
                    {
                        collected += (d.OriginalAmount - d.RemainingAmount);
                    }
                }

                foreach (var b in rBills)
                {
                    if (!processedBillNos.Contains(b.BillNo) && b.IsFullyPaid && b.ReceiptDate.HasValue && b.ReceiptDate.Value >= start && b.ReceiptDate.Value <= end)
                    {
                        collected += (decimal)b.TotalAmount;
                    }
                }

                decimal totalResp = bf + sales;
                decimal debt = Math.Max(0m, totalResp - collected);

                result.Add(new SalesRepCustomRangeItem
                {
                    SalesRep = rep,
                    BroughtForward = bf,
                    Sales = sales,
                    Collected = collected,
                    Outstanding = debt
                });
            }

            return result;
        }

        // 3. Product Movement Details with Delivering Deduction Logic
        public async Task<ProductDetailsReportViewModel> GetProductDetailsReportAsync(
            string? selectedRep = null, 
            DateTime? startDate = null,
            DateTime? endDate = null,
            int? credit = null,
            string? userSalesRepCode = null,
            string? userFullName = null,
            string? username = null,
            bool isRestricted = false,
            string? selectedMonth = null)
        {
            var monthKeys = StandardMonthsMap.Keys.ToList();
            var monthLabels = StandardMonthsMap.Values.ToList();

            var allReps = await _db.SalesBills
                .Where(b => !string.IsNullOrEmpty(b.SalesRep))
                .Select(b => b.SalesRep)
                .Distinct()
                .OrderBy(r => r)
                .ToListAsync();
            allReps = allReps.Where(r => !SalesRepHelper.IsCode(r)).ToList();

            bool isRestrictedRep = isRestricted || !string.IsNullOrWhiteSpace(userSalesRepCode);
            var (filterReps, selectedRepForUi, hasMultipleAssigned) = SalesRepHelper.ResolveFilter(
                isRestrictedRep, userSalesRepCode, selectedRep, allReps);

            var billQuery = _db.SalesBills.AsNoTracking().Where(b => !b.IsCancelled).AsQueryable();
            billQuery = ModernTradeScopeHelper.ApplySalesBillScope(billQuery, username, filterReps);
            if (startDate.HasValue)
            {
                var sDate = startDate.Value.Date;
                billQuery = billQuery.Where(b => b.BillDate >= sDate);
            }
            if (endDate.HasValue)
            {
                var eDate = endDate.Value.Date.AddDays(1).AddTicks(-1);
                billQuery = billQuery.Where(b => b.BillDate <= eDate);
            }
            if (credit.HasValue)
            {
                billQuery = billQuery.Where(b => b.Credit == credit.Value);
            }
            if (!startDate.HasValue && !endDate.HasValue && !string.IsNullOrEmpty(selectedMonth))
            {
                if (DateTime.TryParse(selectedMonth + "-01", out var mDate))
                {
                    var startOfMonth = new DateTime(mDate.Year, mDate.Month, 1);
                    var endOfMonth = startOfMonth.AddMonths(1);
                    billQuery = billQuery.Where(b => b.SourceMonth == selectedMonth || (b.BillDate >= startOfMonth && b.BillDate < endOfMonth));
                }
                else
                {
                    billQuery = billQuery.Where(b => b.SourceMonth == selectedMonth);
                }
            }

            var bills = await billQuery
                .Select(b => new {
                    b.BillNo,
                    b.BillDate,
                    b.SourceMonth,
                    SalesRep = string.IsNullOrEmpty(b.SalesRep) ? "ไม่ระบุ" : b.SalesRep
                }).ToListAsync();

            var billNos = bills.Select(b => b.BillNo).Distinct().ToList();

            var items = await _db.SalesBillItems
                .Where(i => billNos.Contains(i.BillNo) && i.Amount > 0 && (i.ProductName == null || (!i.ProductName.Contains("แถม") && !i.ProductName.Contains("ชดเชย") && !i.ProductName.Contains("พิเศษ"))))
                .Select(i => new {
                    i.BillNo,
                    i.ProductCode,
                    i.ProductName,
                    i.Qty,
                    i.Unit,
                    i.Price,
                    i.Amount
                }).ToListAsync();

            var deliveringBillNos = await _db.OutstandingDebts
                .Where(d => billNos.Contains(d.BillNo) && d.Status == DebtStatus.Delivering)
                .Select(d => d.BillNo)
                .Distinct()
                .ToListAsync();
            var deliveringSet = new HashSet<string>(deliveringBillNos);

            var uiReps = isRestrictedRep && !string.IsNullOrWhiteSpace(userSalesRepCode)
                ? SalesRepHelper.GetAssignedSalesReps(userSalesRepCode, allReps)
                : allReps;

            var vm = new ProductDetailsReportViewModel
            {
                MonthKeys = monthKeys,
                Months = monthLabels,
                SalesReps = uiReps,
                SelectedSalesRep = selectedRepForUi,
                SelectedMonth = selectedMonth,
                StartDate = startDate,
                EndDate = endDate,
                Credit = credit,
                IsRestrictedRep = isRestrictedRep && uiReps.Count > 0
            };

            var targetReps = (filterReps != null && filterReps.Count > 0)
                ? filterReps
                : allReps;
            List<string> targetMonths;
            if (!string.IsNullOrEmpty(selectedMonth))
            {
                targetMonths = new List<string> { selectedMonth };
            }
            else if (startDate.HasValue || endDate.HasValue || credit.HasValue)
            {
                var derivedMonths = bills
                    .Select(b => !string.IsNullOrEmpty(b.SourceMonth) ? b.SourceMonth : b.BillDate.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture))
                    .Distinct()
                    .OrderBy(m => m)
                    .ToList();
                targetMonths = derivedMonths.Any() ? derivedMonths : monthKeys;
            }
            else
            {
                targetMonths = monthKeys;
            }

            foreach (var rep in targetReps)
            {
                var repReport = new SalesRepProductReport { SalesRep = rep };

                foreach (var mk in targetMonths)
                {
                    var repMonthBills = bills.Where(b => (b.SalesRep != null && (b.SalesRep == rep || b.SalesRep.Trim() == rep.Trim())) && (b.SourceMonth == mk || b.BillDate.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) == mk)).Select(b => b.BillNo).ToHashSet();
                    if (!repMonthBills.Any()) continue;

                    var monthItems = items.Where(i => repMonthBills.Contains(i.BillNo)).ToList();
                    if (!monthItems.Any()) continue;

                    var monthMovement = new RepMonthlyProductMovement
                    {
                        MonthKey = mk,
                        MonthNameThai = StandardMonthsMap.ContainsKey(mk) ? StandardMonthsMap[mk] : mk
                    };

                    var groupedProducts = monthItems
                        .GroupBy(i => new { 
                            i.ProductCode, 
                            i.ProductName, 
                            Unit = ProductCatalogService.GetUnit(i.ProductCode, i.ProductName, i.Unit), 
                            i.Price 
                        })
                        .Select(g => {
                            decimal totalQty = g.Sum(x => x.Qty);
                            decimal totalAmt = g.Sum(x => x.Amount);
                            decimal delQty = g.Where(x => deliveringSet.Contains(x.BillNo)).Sum(x => x.Qty);
                            decimal delAmt = g.Where(x => deliveringSet.Contains(x.BillNo)).Sum(x => x.Amount);
                            return new ProductMovementGroup
                            {
                                ProductCode = g.Key.ProductCode,
                                ProductName = g.Key.ProductName,
                                Price = g.Key.Price,
                                Unit = g.Key.Unit,
                                TotalQty = totalQty,
                                TotalAmount = totalAmt,
                                DeliveringQty = delQty,
                                DeliveringAmount = delAmt
                            };
                        })
                        .OrderBy(p => p.ProductCode)
                        .ToList();

                    monthMovement.Products = groupedProducts;
                    repReport.MonthlyMovements.Add(monthMovement);
                }

                if (repReport.MonthlyMovements.Any())
                {
                    vm.RepReports.Add(repReport);
                }
            }

            return vm;
        }

        // Export Matrix Excel
        public async Task<byte[]> ExportMatrixExcelAsync(SalesSummaryMatrixViewModel vm)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage();
            var ws = pkg.Workbook.Worksheets.Add("สรุปยอดขาย-ยอดเก็บรายเดือน");

            ws.Cells["A1"].Value = "บริษัท รอแยล-ดี (ไทยแลนด์) จำกัด";
            ws.Cells["A1:J1"].Merge = true;
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.Font.Size = 14;
            ws.Cells["A1"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A2"].Value = "รายงานสรุปยอดขายและประสิทธิภาพการเก็บเงินรายผู้แทน (ม.ค. - ส.ค. 2569)";
            ws.Cells["A2:J2"].Merge = true;
            ws.Cells["A2"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            int row = 4;
            ws.Cells[row, 1].Value = "ผู้แทนขาย";
            for (int mi = 0; mi < vm.Months.Count; mi++)
            {
                ws.Cells[row, mi + 2].Value = vm.Months[mi];
            }
            ws.Cells[row, vm.Months.Count + 2].Value = "รวมทั้งสิ้น (YTD)";
            ws.Cells[row, 1, row, vm.Months.Count + 2].Style.Font.Bold = true;
            ws.Cells[row, 1, row, vm.Months.Count + 2].Style.Fill.PatternType = ExcelFillStyle.Solid;
            ws.Cells[row, 1, row, vm.Months.Count + 2].Style.Fill.BackgroundColor.SetColor(Color.FromArgb(26, 41, 66));
            ws.Cells[row, 1, row, vm.Months.Count + 2].Style.Font.Color.SetColor(Color.White);
            ws.Cells[row, 1, row, vm.Months.Count + 2].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            foreach (var rep in vm.RepRows)
            {
                row++;
                ws.Cells[row, 1].Value = rep.SalesRep;
                for (int mi = 0; mi < rep.MonthlyData.Count; mi++)
                {
                    var m = rep.MonthlyData[mi];
                    ws.Cells[row, mi + 2].Value = $"ยกมา: {m.BroughtForward:N0}\nขาย: {m.TotalSales:N0}\nฐานหนี้: {m.TotalResponsible:N0}\nเก็บ: {m.TotalCollected:N0}\nค้าง: {m.Outstanding:N0}\nKPI: {m.CollectionRateOnBase}%";
                    ws.Cells[row, mi + 2].Style.WrapText = true;
                }
                ws.Cells[row, rep.MonthlyData.Count + 2].Value = $"ยกมาต้นปี: {rep.InitialBroughtForward:N0}\nขายรวม: {rep.TotalSales:N0}\nรวมฐานหนี้: {rep.TotalResponsible:N0}\nเก็บรวม: {rep.TotalCollected:N0}\nหนี้ค้าง: {rep.TotalOutstanding:N0}\nKPI: {rep.OverallCollectionRateOnBase}%";
                ws.Cells[row, rep.MonthlyData.Count + 2].Style.WrapText = true;
                ws.Cells[row, rep.MonthlyData.Count + 2].Style.Font.Bold = true;
            }

            // Total row
            row++;
            ws.Cells[row, 1].Value = "รวมทั้งบริษัท (Total)";
            ws.Cells[row, 1].Style.Font.Bold = true;
            for (int mi = 0; mi < vm.TotalCompany.MonthlyData.Count; mi++)
            {
                var m = vm.TotalCompany.MonthlyData[mi];
                ws.Cells[row, mi + 2].Value = $"ยกมา: {m.BroughtForward:N0}\nขาย: {m.TotalSales:N0}\nฐานหนี้: {m.TotalResponsible:N0}\nเก็บ: {m.TotalCollected:N0}\nค้าง: {m.Outstanding:N0}\nKPI: {m.CollectionRateOnBase}%";
                ws.Cells[row, mi + 2].Style.WrapText = true;
                ws.Cells[row, mi + 2].Style.Font.Bold = true;
            }
            ws.Cells[row, vm.TotalCompany.MonthlyData.Count + 2].Value = $"ยกมาต้นปี: {vm.TotalCompany.InitialBroughtForward:N0}\nขายรวม: {vm.TotalCompany.TotalSales:N0}\nรวมฐานหนี้: {vm.TotalCompany.TotalResponsible:N0}\nเก็บรวม: {vm.TotalCompany.TotalCollected:N0}\nหนี้ค้าง: {vm.TotalCompany.TotalOutstanding:N0}\nKPI: {vm.TotalCompany.OverallCollectionRateOnBase}%";
            ws.Cells[row, vm.TotalCompany.MonthlyData.Count + 2].Style.WrapText = true;
            ws.Cells[row, vm.TotalCompany.MonthlyData.Count + 2].Style.Font.Bold = true;

            ws.Cells[ws.Dimension.Address].AutoFitColumns();
            return await pkg.GetAsByteArrayAsync();
        }

        // Export Product Details Excel
        public async Task<byte[]> ExportProductDetailsExcelAsync(ProductDetailsReportViewModel vm)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage();
            var ws = pkg.Workbook.Worksheets.Add("รายละเอียดสินค้าที่ขาย");

            ws.Cells["A1"].Value = "บริษัท รอแยล-ดี (ไทยแลนด์) จำกัด";
            ws.Cells["A1:G1"].Merge = true;
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.Font.Size = 14;
            ws.Cells["A1"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A2"].Value = "รายงานการเคลื่อนไหวสินค้าแยกตาม???????และราย???";
            ws.Cells["A2:G2"].Merge = true;
            ws.Cells["A2"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            int row = 4;
            string[] headers = { "ผู้แทนขาย", "เดือน", "รหัสสินค้า", "ชื่อสินค้า", "จำนวนขายสุทธิ (หน่วย)", "ราคาต่อหน่วย", "ยอดเงินสุทธิ (บาท)" };
            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cells[row, c + 1].Value = headers[c];
                ws.Cells[row, c + 1].Style.Font.Bold = true;
                ws.Cells[row, c + 1].Style.Fill.PatternType = ExcelFillStyle.Solid;
                ws.Cells[row, c + 1].Style.Fill.BackgroundColor.SetColor(Color.FromArgb(25, 135, 84));
                ws.Cells[row, c + 1].Style.Font.Color.SetColor(Color.White);
                ws.Cells[row, c + 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            }

            foreach (var rep in vm.RepReports)
            {
                foreach (var m in rep.MonthlyMovements)
                {
                    foreach (var p in m.Products)
                    {
                        row++;
                        ws.Cells[row, 1].Value = rep.SalesRep;
                        ws.Cells[row, 2].Value = m.MonthNameThai;
                        ws.Cells[row, 3].Value = p.ProductCode;
                        ws.Cells[row, 4].Value = p.ProductName;
                        ws.Cells[row, 5].Value = $"{p.NetQty:N0} {p.Unit}";
                        ws.Cells[row, 6].Value = p.NetAmount;
                        ws.Cells[row, 6].Style.Numberformat.Format = "#,##0.00";
                    }
                }
            }

            ws.Cells[ws.Dimension.Address].AutoFitColumns();
            return await pkg.GetAsByteArrayAsync();
        }

        public async Task<List<SalesReportData>> GetSalesSummaryAsync(DateTime? from = null, DateTime? to = null, int? credit = null)
        {
            var billQ = _db.SalesBills.Where(b => !b.IsCancelled).AsQueryable();
            if (from.HasValue) billQ = billQ.Where(b => b.BillDate >= from.Value.Date);
            if (to.HasValue) billQ = billQ.Where(b => b.BillDate <= to.Value.Date.AddDays(1).AddTicks(-1));
            if (credit.HasValue) billQ = billQ.Where(b => b.Credit == credit.Value);

            var rawBills = await billQ
                .Select(b => new { b.SalesRep, b.TotalAmount })
                .ToListAsync();

            var sales = rawBills
                .GroupBy(b => b.SalesRep)
                .Select(g => new { SalesRep = g.Key, Total = g.Sum(b => b.TotalAmount) })
                .ToList();

            var rawPayments = await _db.PaymentRecords
                .Include(p => p.OutstandingDebt)
                .Select(p => new { SalesRep = p.OutstandingDebt!.SalesRep, p.PaidAmount })
                .ToListAsync();

            var collected = rawPayments
                .GroupBy(p => p.SalesRep)
                .Select(g => new { SalesRep = g.Key, Total = g.Sum(p => p.PaidAmount) })
                .ToList();

            var rawDebts = await _db.OutstandingDebts
                .Where(d => d.Status == DebtStatus.Outstanding || d.Status == DebtStatus.Installment)
                .Select(d => new { d.SalesRep, d.RemainingAmount })
                .ToListAsync();

            var outstanding = rawDebts
                .GroupBy(d => d.SalesRep)
                .Select(g => new { SalesRep = g.Key, Total = g.Sum(d => d.RemainingAmount) })
                .ToList();

            var allReps = sales.Select(s => s.SalesRep)
                .Union(outstanding.Select(o => o.SalesRep))
                .Where(r => !string.IsNullOrEmpty(r) && !SalesRepHelper.IsCode(r))
                .Distinct().ToList();

            return allReps.Select(rep => new SalesReportData
            {
                SalesRep = rep ?? "ไม่ระบุ",
                TotalSales = sales.FirstOrDefault(s => s.SalesRep == rep)?.Total ?? 0,
                TotalCollected = collected.FirstOrDefault(c => c.SalesRep == rep)?.Total ?? 0,
                Outstanding = outstanding.FirstOrDefault(o => o.SalesRep == rep)?.Total ?? 0
            }).OrderBy(r => r.SalesRep).ToList();
        }

        public async Task<byte[]> ExportToExcelAsync(List<SalesReportData> data, DateTime? from, DateTime? to)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;
            using var pkg = new ExcelPackage();
            var ws = pkg.Workbook.Worksheets.Add("รายงาน???????");

            ws.Cells["A1"].Value = "บริษัท รอแยล-ดี (ไทยแลนด์) จำกัด";
            ws.Cells["A1:G1"].Merge = true;
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.Font.Size = 14;
            ws.Cells["A1"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            ws.Cells["A2"].Value = "รายงานยอดขาย-เก็บเงิน-หนี้คงค้าง แยกตาม???????";
            ws.Cells["A2:G2"].Merge = true;
            ws.Cells["A2"].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;

            string period = (from.HasValue && to.HasValue) ?
                $"วันที่ {from:dd/MM/yyyy} ถึง {to:dd/MM/yyyy}" : "ทั้งหมด";
            ws.Cells["A3"].Value = $"ช่วงเวลา: {period}";
            ws.Cells["A3:F3"].Merge = true;

            int row = 5;
            string[] headers = { "ลำดับ", "ผู้แทนขาย", "ยอดขาย (บาท)", "ยอดเก็บได้ (บาท)", "หนี้คงค้าง (บาท)", "% เก็บได้" };
            for (int c = 0; c < headers.Length; c++)
            {
                ws.Cells[row, c + 1].Value = headers[c];
                ws.Cells[row, c + 1].Style.Font.Bold = true;
                ws.Cells[row, c + 1].Style.Fill.PatternType = ExcelFillStyle.Solid;
                ws.Cells[row, c + 1].Style.Fill.BackgroundColor.SetColor(Color.FromArgb(0, 112, 185));
                ws.Cells[row, c + 1].Style.Font.Color.SetColor(Color.White);
                ws.Cells[row, c + 1].Style.HorizontalAlignment = ExcelHorizontalAlignment.Center;
            }

            int idx = 1;
            foreach (var d in data)
            {
                row++;
                decimal pct = d.TotalSales > 0 ? Math.Round(d.TotalCollected / d.TotalSales * 100, 1) : 0;
                ws.Cells[row, 1].Value = idx++;
                ws.Cells[row, 2].Value = d.SalesRep;
                ws.Cells[row, 3].Value = d.TotalSales;
                ws.Cells[row, 4].Value = d.TotalCollected;
                ws.Cells[row, 5].Value = d.Outstanding;
                ws.Cells[row, 6].Value = pct;
                ws.Cells[row, 3, row, 6].Style.Numberformat.Format = "#,##0.00";
                if (idx % 2 == 0)
                {
                    ws.Cells[row, 1, row, 6].Style.Fill.PatternType = ExcelFillStyle.Solid;
                    ws.Cells[row, 1, row, 6].Style.Fill.BackgroundColor.SetColor(Color.FromArgb(230, 242, 255));
                }
            }

            row++;
            ws.Cells[row, 1, row, 2].Merge = true;
            ws.Cells[row, 1].Value = "รวม??????";
            ws.Cells[row, 1].Style.Font.Bold = true;
            ws.Cells[row, 3].Value = data.Sum(d => d.TotalSales);
            ws.Cells[row, 4].Value = data.Sum(d => d.TotalCollected);
            ws.Cells[row, 5].Value = data.Sum(d => d.Outstanding);
            ws.Cells[row, 3, row, 5].Style.Numberformat.Format = "#,##0.00";
            ws.Cells[row, 3, row, 5].Style.Font.Bold = true;

            row += 2;
            string[] sigTitles = { "ผู้รายงาน", "ผู้ตรวจสอบ", "ผู้มีอำนาจ", "ผู้แทนขาย" };
            for (int s = 0; s < 4; s++)
            {
                int col = s * 2 + 1;
                ws.Cells[row + 2, col].Value = $"({sigTitles[s]})";
                ws.Cells[row + 3, col].Value = $"วันที่.........................";
            }

            ws.Cells[ws.Dimension.Address].AutoFitColumns();
            ws.Column(2).Width = 25;

            return await pkg.GetAsByteArrayAsync();
        }

        public async Task<List<WaitingGoodsData>> GetWaitingGoodsAsync()
        {
            var debts = await _db.OutstandingDebts
                .Where(d => d.Status == DebtStatus.WaitingGoods)
                .OrderBy(d => d.BillDate)
                .ToListAsync();

            var billNos = debts.Select(d => d.BillNo).Distinct().ToList();
            var pendingProducts = await _db.PendingProducts
                .Where(p => billNos.Contains(p.BillNo))
                .ToListAsync();
            var billItems = await _db.SalesBillItems
                .Where(p => billNos.Contains(p.BillNo))
                .ToListAsync();

            var result = new List<WaitingGoodsData>();
            foreach(var d in debts)
            {
                var debtPending = pendingProducts.Where(p => p.OutstandingDebtId == d.Id || p.BillNo == d.BillNo).ToList();
                var displayProducts = new List<SalesBillItem>();

                if (debtPending.Any())
                {
                    foreach (var pp in debtPending)
                    {
                        var matchedItem = billItems.FirstOrDefault(i => i.BillNo == d.BillNo && i.ProductCode == pp.ProductCode);
                        displayProducts.Add(new SalesBillItem
                        {
                            BillNo = d.BillNo,
                            ProductCode = pp.ProductCode,
                            ProductName = pp.ProductName,
                            Qty = pp.Quantity,
                            Unit = matchedItem?.Unit ?? "ชิ้น",
                            Price = matchedItem?.Price ?? 0,
                            Amount = (matchedItem?.Price ?? 0) * pp.Quantity
                        });
                    }
                }
                else
                {
                    displayProducts = billItems.Where(p => p.BillNo == d.BillNo).ToList();
                }

                result.Add(new WaitingGoodsData
                {
                    BillNo = d.BillNo,
                    BillDate = d.BillDate,
                    CustomerName = d.CustomerName,
                    District = d.District,
                    Province = d.Province,
                    SalesRep = d.SalesRep,
                    Products = displayProducts
                });
            }
            return result;
        }
        public static string CleanThai(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "";
            var res = s.Replace("คุณ", "").Replace("นาย", "").Replace("นางสาว", "").Replace("นาง", "").Replace("น.ส.", "");
            res = res.Replace("์", ""); // remove garun
            res = res.Replace(" ", "").Trim().ToLower();
            return res;
        }

        public static List<string> ResolveMatchingReps(string? repCode, string? fullName, string? username, List<string> dbReps)
        {
            var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var candidates = new List<string>();

            if (!string.IsNullOrWhiteSpace(repCode))
            {
                candidates.AddRange(repCode.Split(new[] { ',', ';', '/' }, StringSplitOptions.RemoveEmptyEntries));
            }
            if (!string.IsNullOrWhiteSpace(fullName))
            {
                var cleaned = fullName.Replace("คุณ", "").Replace("นาย", "").Replace("นางสาว", "").Replace("นาง", "").Replace("น.ส.", "");
                var parts = cleaned.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                candidates.AddRange(parts);
            }
            if (!string.IsNullOrWhiteSpace(username))
            {
                candidates.Add(username);
            }

            foreach (var cand in candidates)
            {
                var cTrim = cand.Trim();
                if (cTrim.Length < 2) continue;

                if (SalesRepHelper.CodeToNamesMap.TryGetValue(cTrim, out var codeMapped))
                {
                    foreach (var name in codeMapped)
                    {
                        var found = dbReps.FirstOrDefault(r => r.Equals(name, StringComparison.OrdinalIgnoreCase) || r.Contains(name));
                        if (found != null) matched.Add(found);
                    }
                    continue;
                }
                if (SalesRepHelper.IsCode(cTrim)) continue;

                var cClean = CleanThai(cTrim);

                foreach (var dbRep in dbReps)
                {
                    if (string.Equals(dbRep, cTrim, StringComparison.OrdinalIgnoreCase))
                    {
                        matched.Add(dbRep);
                        continue;
                    }

                    var dbClean = CleanThai(dbRep);
                    if (dbClean == cClean || dbClean.StartsWith(cClean) || cClean.StartsWith(dbClean))
                    {
                        matched.Add(dbRep);
                        continue;
                    }

                    // Special phonetic/spelling tolerance: e.g. ธนศักดิ์ vs ธนาศักดิ์
                    if ((cClean.Contains("ธนศักดิ") || cClean.Contains("ธนาศักดิ")) && 
                        (dbClean.Contains("ธนศักดิ") || dbClean.Contains("ธนาศักดิ")))
                    {
                        matched.Add(dbRep);
                        continue;
                    }
                }
            }

            return matched.OrderBy(x => x).ToList();
        }

        public static List<Month25Option> BuildMonth25Options(int count = 14)
        {
            var thaiMonthAbbr = new[] { "", "ม.ค.", "ก.พ.", "มี.ค.", "เม.ย.", "พ.ค.", "มิ.ย.", "ก.ค.", "ส.ค.", "ก.ย.", "ต.ค.", "พ.ย.", "ธ.ค." };
            var availableMonths25 = new List<Month25Option>();
            var nowTH = DateTime.UtcNow.AddHours(7);
            var baseMonth = nowTH.Day > 25 ? new DateTime(nowTH.Year, nowTH.Month, 1).AddMonths(1) : new DateTime(nowTH.Year, nowTH.Month, 1);

            for (int i = 0; i < count; i++)
            {
                var target = baseMonth.AddMonths(-i);
                int y = target.Year;
                int m = target.Month;
                var s25 = m == 1 ? new DateTime(y - 1, 12, 26) : new DateTime(y, m - 1, 26);
                var e25 = new DateTime(y, m, 25);
                var thaiYearShort = (y + 543) % 100;
                availableMonths25.Add(new Month25Option
                {
                    Key = $"{y}-{m:D2}",
                    Label = $"รอบตัด 25 {thaiMonthAbbr[m]} {thaiYearShort:D2} ({s25:dd/MM/yy} - {e25:dd/MM/yy})",
                    StartDate = s25,
                    EndDate = e25
                });
            }
            return availableMonths25;
        }

        public static (DateTime? StartDate, DateTime? EndDate, string SelectedMonth25) ResolveMonth25Dates(
            string? month25, DateTime? startDate, DateTime? endDate, List<Month25Option> availableMonths25)
        {
            if (!string.IsNullOrWhiteSpace(month25))
            {
                var opt = availableMonths25.FirstOrDefault(x => x.Key == month25.Trim());
                if (opt != null)
                {
                    return (opt.StartDate, opt.EndDate, opt.Key);
                }
            }
            return (startDate, endDate, "");
        }

        private static IQueryable<SalesBillItem> ApplyMultiPatternILikeFilter(
            IQueryable<SalesBillItem> itemQuery, string? rawInput, bool isProductCode)
        {
            if (string.IsNullOrWhiteSpace(rawInput)) return itemQuery;

            var codes = rawInput
                .Split(new[] { ',', ';', ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (codes.Count == 0) return itemQuery;

            if (codes.Count == 1)
            {
                var code = codes[0];
                return isProductCode
                    ? itemQuery.Where(i => EF.Functions.ILike(i.ProductCode ?? "", "%" + code + "%"))
                    : itemQuery.Where(i => EF.Functions.ILike(i.SalesBill.CustomerCode ?? "", "%" + code + "%"));
            }

            var param = System.Linq.Expressions.Expression.Parameter(typeof(SalesBillItem), "i");
            System.Linq.Expressions.Expression propExpr = isProductCode
                ? System.Linq.Expressions.Expression.Property(param, nameof(SalesBillItem.ProductCode))
                : System.Linq.Expressions.Expression.Property(
                    System.Linq.Expressions.Expression.Property(param, nameof(SalesBillItem.SalesBill)),
                    nameof(SalesBill.CustomerCode));
            var coalesced = System.Linq.Expressions.Expression.Coalesce(propExpr, System.Linq.Expressions.Expression.Constant(""));
            var efFunctions = System.Linq.Expressions.Expression.Constant(EF.Functions);
            var ilikeMethod = typeof(NpgsqlDbFunctionsExtensions).GetMethod(
                nameof(NpgsqlDbFunctionsExtensions.ILike),
                new[] { typeof(DbFunctions), typeof(string), typeof(string) });

            System.Linq.Expressions.Expression? body = null;
            foreach (var c in codes)
            {
                var call = ilikeMethod != null
                    ? System.Linq.Expressions.Expression.Call(ilikeMethod, efFunctions, coalesced, System.Linq.Expressions.Expression.Constant("%" + c + "%"))
                    : System.Linq.Expressions.Expression.Call(coalesced, typeof(string).GetMethod(nameof(string.Contains), new[] { typeof(string) })!, System.Linq.Expressions.Expression.Constant(c));
                body = body == null ? call : System.Linq.Expressions.Expression.OrElse(body, call);
            }

            if (body == null) return itemQuery;
            var lambda = System.Linq.Expressions.Expression.Lambda<Func<SalesBillItem, bool>>(body, param);
            return itemQuery.Where(lambda);
        }

        public async Task<CustomerProductViewModel> GetCustomerProductReportAsync(
            string? selectedRep, 
            DateTime? startDate = null,
            DateTime? endDate = null,
            int? credit = null,
            string? q = null,
            string? userSalesRepCode = null,
            string? userFullName = null,
            string? username = null,
            string? selectedMonth = null, 
            DateTime? selectedDate = null,
            string? region = null,
            string? province = null,
            string? district = null,
            string? userAllowedRegion = null,
            string? userAllowedProvinces = null,
            string? userAllowedDistricts = null,
            bool isRestricted = false,
            string? month25 = null)
        {
            var availableMonths25 = BuildMonth25Options();
            var (effStartDate, effEndDate, selectedM25) = ResolveMonth25Dates(month25, startDate, endDate, availableMonths25);
            var allDbReps = await _db.SalesBills
                .Where(b => b.SalesRep != null && b.SalesRep != "")
                .Select(b => b.SalesRep)
                .Distinct()
                .OrderBy(x => x)
                .ToListAsync();
            allDbReps = allDbReps.Where(r => !SalesRepHelper.IsCode(r)).ToList();

            var areaScope = RegionHelper.ResolveAreaFilter(
                isRestricted, userAllowedRegion, userAllowedProvinces, region, province);

            var vm = new CustomerProductViewModel
            {
                SearchQuery = q,
                SelectedRep = selectedRep,
                SelectedMonth = selectedMonth,
                SelectedMonth25 = selectedM25,
                AvailableMonths25 = availableMonths25,
                SelectedDate = selectedDate,
                StartDate = effStartDate,
                EndDate = effEndDate,
                Credit = credit,
                AllMonths = StandardMonthsMap,
                SelectedRegion = areaScope.SelectedRegion,
                SelectedProvince = areaScope.SelectedProvince,
                SelectedDistrict = district ?? "",
                AvailableRegions = areaScope.AvailableRegions,
                AvailableProvinces = areaScope.AvailableProvinces,
                HasRegionRestriction = areaScope.HasRegionRestriction,
                HasProvinceRestriction = areaScope.HasProvinceRestriction,
                RegionProvincesMap = areaScope.RegionProvincesMap,
                ProvinceDistricts = ThailandDistrictData.All,
                IsRestricted = isRestricted
            };

            var query = _db.SalesBillItems
                .Include(i => i.SalesBill)
                .AsQueryable()
                .Where(i => i.Price > 0 && !i.SalesBill.IsCancelled);

            // 1. Area filtering
            if (areaScope.EffectiveProvinceVariants != null && areaScope.EffectiveProvinceVariants.Count > 0)
            {
                query = RegionHelper.ApplySalesBillItemAreaFilter(query, areaScope);
            }

            if (!string.IsNullOrEmpty(userAllowedDistricts))
            {
                var rawDist = userAllowedDistricts.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim());
                var allowedDistList = RegionHelper.ExpandDistrictVariants(rawDist);
                if (allowedDistList != null && allowedDistList.Count > 0)
                {
                    query = query.Where(i => allowedDistList.Contains(i.SalesBill.District));
                }
            }

            if (!string.IsNullOrEmpty(district))
            {
                var distVariants = RegionHelper.ExpandDistrictVariants(new[] { district });
                query = query.Where(i => distVariants.Contains(i.SalesBill.District) || i.SalesBill.District.Contains(district));
            }

            // 2. Sales rep filtering
            var (filterReps, selectedRepForUi, _) = SalesRepHelper.ResolveFilter(
                isRestricted, userSalesRepCode, selectedRep, allDbReps);

            var assignedReps = isRestricted && !string.IsNullOrWhiteSpace(userSalesRepCode)
                ? SalesRepHelper.GetAssignedSalesReps(userSalesRepCode, allDbReps)
                : allDbReps;

            vm.AllReps = assignedReps;
            vm.SelectedRep = selectedRepForUi ?? "";

            query = ModernTradeScopeHelper.ApplySalesBillItemScope(query, username, filterReps);

            if (effStartDate.HasValue)
            {
                var sDate = effStartDate.Value.Date;
                query = query.Where(i => i.SalesBill.BillDate >= sDate);
            }
            if (effEndDate.HasValue)
            {
                var eDate = effEndDate.Value.Date.AddDays(1).AddTicks(-1);
                query = query.Where(i => i.SalesBill.BillDate <= eDate);
            }
            if (credit.HasValue)
            {
                query = query.Where(i => i.SalesBill.Credit == credit.Value);
            }
            if (!effStartDate.HasValue && !effEndDate.HasValue)
            {
                if (selectedDate.HasValue)
                    query = query.Where(i => i.SalesBill.BillDate.Date == selectedDate.Value.Date);

                if (!string.IsNullOrEmpty(selectedMonth))
                {
                    if (DateTime.TryParse(selectedMonth + "-01", out var mDate))
                    {
                        var startOfMonth = new DateTime(mDate.Year, mDate.Month, 1);
                        var endOfMonth = startOfMonth.AddMonths(1);
                        query = query.Where(i => i.SalesBill.SourceMonth == selectedMonth || (i.SalesBill.BillDate >= startOfMonth && i.SalesBill.BillDate < endOfMonth));
                    }
                    else
                    {
                        query = query.Where(i => i.SalesBill.SourceMonth == selectedMonth);
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(q))
            {
                var qClean = "%" + q.Trim() + "%";
                var qTrim = q.Trim();
                if (SalesRepHelper.CodeToNamesMap.TryGetValue(qTrim, out var codeReps) && codeReps.Count > 0)
                {
                    query = query.Where(i =>
                        (i.SalesBill.CustomerCode != null && EF.Functions.ILike(i.SalesBill.CustomerCode, qClean)) ||
                        (i.SalesBill.CustomerName != null && EF.Functions.ILike(i.SalesBill.CustomerName, qClean)) ||
                        (i.ProductCode != null && EF.Functions.ILike(i.ProductCode, qClean)) ||
                        (i.ProductName != null && EF.Functions.ILike(i.ProductName, qClean)) ||
                        (i.SalesBill.SalesRep != null && codeReps.Contains(i.SalesBill.SalesRep))
                    );
                }
                else
                {
                    query = query.Where(i =>
                        (i.SalesBill.CustomerCode != null && EF.Functions.ILike(i.SalesBill.CustomerCode, qClean)) ||
                        (i.SalesBill.CustomerName != null && EF.Functions.ILike(i.SalesBill.CustomerName, qClean)) ||
                        (i.ProductCode != null && EF.Functions.ILike(i.ProductCode, qClean)) ||
                        (i.ProductName != null && EF.Functions.ILike(i.ProductName, qClean)) ||
                        (i.SalesBill.SalesRep != null && EF.Functions.ILike(i.SalesBill.SalesRep, qClean))
                    );
                }
            }

            var items = await query.AsNoTracking().Select(i => new {
                CustCode = i.SalesBill.CustomerCode,
                Cust = i.SalesBill.CustomerName,
                Rep = i.SalesBill.SalesRep,
                Province = i.SalesBill.Province,
                District = i.SalesBill.District,
                Credit = i.SalesBill.Credit,
                Year = i.SalesBill.BillDate.Year,
                Month = i.SalesBill.BillDate.Month,
                ProductCode = i.ProductCode,
                ProductName = i.ProductName,
                Unit = i.Unit,
                Price = i.Price,
                Qty = i.Qty,
                Amount = i.Amount
            }).ToListAsync();

            var grouped = items.GroupBy(i => new { 
                    CustCode = i.CustCode,
                    Cust = i.Cust, 
                    Rep = i.Rep, 
                    Code = i.ProductCode, 
                    Name = i.ProductName, 
                    Price = i.Price
                })
                .Select(g => {
                    var uniqueMonths = g.Select(x => new { x.Year, x.Month })
                                        .Distinct()
                                        .OrderBy(m => m.Year).ThenBy(m => m.Month)
                                        .Select(m => $"{m.Month:D2}/{m.Year}")
                                        .ToList();
                    string monthDisplay = "";
                    if (uniqueMonths.Count == 1) monthDisplay = uniqueMonths[0];
                    else if (uniqueMonths.Count > 1) monthDisplay = uniqueMonths.First() + "-" + uniqueMonths.Last();
                    
                    return new CustomerProductItem
                    {
                        Month = monthDisplay,
                        CustomerCode = g.Key.CustCode ?? "",
                        CustomerName = g.Key.Cust ?? "",
                        SalesRep = g.Key.Rep ?? "",
                        Province = g.FirstOrDefault()?.Province ?? "",
                        District = g.FirstOrDefault()?.District ?? "",
                        ProductCode = g.Key.Code ?? "",
                        ProductName = g.Key.Name ?? "",
                        Unit = ProductCatalogService.GetUnit(g.Key.Code, g.Key.Name, g.FirstOrDefault()?.Unit),
                        Price = g.Key.Price,
                        Credit = g.First().Credit,
                        Qty = g.Sum(x => x.Qty),
                        TotalAmount = g.Sum(x => x.Amount)
                    };
                })
                .OrderBy(x => x.CustomerName).ThenBy(x => x.ProductName)
                .ToList();

            vm.Items = grouped;
            return vm;
        }

        public async Task<byte[]> ExportCustomerProductExcelAsync(CustomerProductViewModel data)
        {
            OfficeOpenXml.ExcelPackage.LicenseContext = OfficeOpenXml.LicenseContext.NonCommercial;
            using var pkg = new OfficeOpenXml.ExcelPackage();
            var ws = pkg.Workbook.Worksheets.Add("รายการขายรายลูกค้า");

            // Page & Print Setup (A4 Landscape, Fit to Width)
            ws.PrinterSettings.PaperSize = OfficeOpenXml.ePaperSize.A4;
            ws.PrinterSettings.Orientation = OfficeOpenXml.eOrientation.Landscape;
            ws.PrinterSettings.FitToPage = true;
            ws.PrinterSettings.FitToWidth = 1;
            ws.PrinterSettings.FitToHeight = 0;
            ws.PrinterSettings.LeftMargin = 0.4M;
            ws.PrinterSettings.RightMargin = 0.4M;
            ws.PrinterSettings.TopMargin = 0.5M;
            ws.PrinterSettings.BottomMargin = 0.5M;
            ws.PrinterSettings.RepeatRows = new OfficeOpenXml.ExcelAddress("$4:$4");

            // Title
            ws.Cells["A1:I1"].Merge = true;
            ws.Cells["A1"].Value = "บริษัท รอแยล-ดี (ไทยแลนด์) จำกัด (สำนักงานใหญ่)";
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.Font.Size = 14;
            ws.Cells["A1"].Style.Font.Name = "Tahoma";
            ws.Cells["A1"].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

            ws.Cells["A2:I2"].Merge = true;
            ws.Cells["A2"].Value = "รายงานรายการขายสินค้าของลูกค้าแต่ละราย";
            ws.Cells["A2"].Style.Font.Bold = true;
            ws.Cells["A2"].Style.Font.Size = 12;
            ws.Cells["A2"].Style.Font.Name = "Tahoma";
            ws.Cells["A2"].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

            var filterParts = new List<string>();
            if (data.StartDate.HasValue || data.EndDate.HasValue)
            {
                filterParts.Add($"ช่วงวันที่: {(data.StartDate.HasValue ? data.StartDate.Value.ToString("dd/MM/yyyy") : "-")} ถึง {(data.EndDate.HasValue ? data.EndDate.Value.ToString("dd/MM/yyyy") : "-")}");
            }
            if (!string.IsNullOrEmpty(data.SelectedRep)) filterParts.Add($"ผู้แทนขาย: {data.SelectedRep}");
            if (!string.IsNullOrEmpty(data.SelectedRegion)) filterParts.Add($"ภาค: {data.SelectedRegion}");
            if (!string.IsNullOrEmpty(data.SelectedProvince)) filterParts.Add($"จังหวัด: {data.SelectedProvince}");
            if (data.Credit.HasValue) filterParts.Add($"เครดิต: {data.Credit} วัน");

            ws.Cells["A3:I3"].Merge = true;
            ws.Cells["A3"].Value = filterParts.Count > 0 ? string.Join(" | ", filterParts) : "เงื่อนไข: ทั้งหมด";
            ws.Cells["A3"].Style.Font.Size = 9;
            ws.Cells["A3"].Style.Font.Name = "Tahoma";
            ws.Cells["A3"].Style.Font.Color.SetColor(System.Drawing.Color.DimGray);
            ws.Cells["A3"].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

            // Headers
            var headers = new[] { "ลำดับ", "เดือน", "รหัสลูกค้า", "ชื่อลูกค้า", "รหัสสินค้า : ชื่อสินค้า", "หน่วยสินค้า", "ราคาต่อหน่วย", "เครดิต(วัน)", "ชื่อผู้แทนขาย" };
            for (int i = 0; i < headers.Length; i++)
            {
                var cell = ws.Cells[4, i + 1];
                cell.Value = headers[i];
                cell.Style.Font.Bold = true;
                cell.Style.Font.Size = 10;
                cell.Style.Font.Name = "Tahoma";
                cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(5, 150, 105)); // #059669
                cell.Style.Font.Color.SetColor(System.Drawing.Color.White);
                cell.Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                cell.Style.VerticalAlignment = OfficeOpenXml.Style.ExcelVerticalAlignment.Center;
                cell.Style.WrapText = true;
            }
            ws.Row(4).Height = 26;

            int row = 5;
            int idx = 1;
            foreach (var item in data.Items)
            {
                ws.Cells[row, 1].Value = idx++;
                ws.Cells[row, 1].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 2].Value = item.Month;
                ws.Cells[row, 2].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 3].Value = item.CustomerCode;
                ws.Cells[row, 3].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 4].Value = item.CustomerName;
                ws.Cells[row, 4].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Left;

                ws.Cells[row, 5].Value = $"{item.ProductCode} : {item.ProductName}";
                ws.Cells[row, 5].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Left;

                ws.Cells[row, 6].Value = item.Unit;
                ws.Cells[row, 6].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 7].Value = item.Price;
                ws.Cells[row, 7].Style.Numberformat.Format = "#,##0.00";
                ws.Cells[row, 7].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Right;

                ws.Cells[row, 8].Value = (item.Credit == 0 || item.Credit == 7) ? "เงินสด" : $"{item.Credit} วัน";
                ws.Cells[row, 8].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 9].Value = item.SalesRep;
                ws.Cells[row, 9].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Left;

                row++;
            }

            int totalRows = row - 1;
            if (totalRows >= 4)
            {
                var tableRange = ws.Cells[4, 1, totalRows, 9];
                tableRange.Style.Border.Top.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
                tableRange.Style.Border.Bottom.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
                tableRange.Style.Border.Left.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
                tableRange.Style.Border.Right.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
                tableRange.Style.Border.Top.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85));
                tableRange.Style.Border.Bottom.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85));
                tableRange.Style.Border.Left.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85));
                tableRange.Style.Border.Right.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85));
                tableRange.Style.WrapText = true;
                tableRange.Style.VerticalAlignment = OfficeOpenXml.Style.ExcelVerticalAlignment.Center;
                tableRange.Style.Font.Name = "Tahoma";
                tableRange.Style.Font.Size = 9.5f;
                ws.Cells[4, 1, 4, 9].Style.Font.Size = 10;
                ws.Cells[4, 1, 4, 9].Style.Font.Bold = true;
            }

            // Column Widths tailored for A4 Landscape
            ws.Column(1).Width = 6;   // ลำดับ
            ws.Column(2).Width = 10;  // เดือน
            ws.Column(3).Width = 13;  // รหัสลูกค้า
            ws.Column(4).Width = 28;  // ชื่อลูกค้า (Wrap)
            ws.Column(5).Width = 34;  // สินค้า (Wrap)
            ws.Column(6).Width = 9;   // หน่วย
            ws.Column(7).Width = 12;  // ราคา
            ws.Column(8).Width = 11;  // เครดิต
            ws.Column(9).Width = 18;  // ผู้แทนขาย (Wrap)

            return await pkg.GetAsByteArrayAsync();
        }

                public async Task<byte[]> ExportCustomerPurchaseSummaryExcelAsync(CustomerPurchaseSummaryViewModel vm)
        {
            OfficeOpenXml.ExcelPackage.LicenseContext = OfficeOpenXml.LicenseContext.NonCommercial;
            using var pkg = new OfficeOpenXml.ExcelPackage();
            var ws = pkg.Workbook.Worksheets.Add("สรุปการซื้อรายลูกค้า");

            // 1. Page & Print Setup (A4 Landscape, Fit to Width)
            ws.PrinterSettings.PaperSize = OfficeOpenXml.ePaperSize.A4;
            ws.PrinterSettings.Orientation = OfficeOpenXml.eOrientation.Landscape;
            ws.PrinterSettings.FitToPage = true;
            ws.PrinterSettings.FitToWidth = 1;
            ws.PrinterSettings.FitToHeight = 0;
            ws.PrinterSettings.LeftMargin = 0.4M;
            ws.PrinterSettings.RightMargin = 0.4M;
            ws.PrinterSettings.TopMargin = 0.5M;
            ws.PrinterSettings.BottomMargin = 0.5M;
            ws.PrinterSettings.HeaderMargin = 0.3M;
            ws.PrinterSettings.FooterMargin = 0.3M;
            ws.PrinterSettings.RepeatRows = new OfficeOpenXml.ExcelAddress("$4:$4");

            // 2. Titles
            ws.Cells["A1:J1"].Merge = true;
            ws.Cells["A1"].Value = "บริษัท รอแยล-ดี (ไทยแลนด์) จำกัด (สำนักงานใหญ่)";
            ws.Cells["A1"].Style.Font.Bold = true;
            ws.Cells["A1"].Style.Font.Size = 14;
            ws.Cells["A1"].Style.Font.Name = "Tahoma";
            ws.Cells["A1"].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
            ws.Cells["A1"].Style.VerticalAlignment = OfficeOpenXml.Style.ExcelVerticalAlignment.Center;

            ws.Cells["A2:J2"].Merge = true;
            ws.Cells["A2"].Value = "รายงานสรุปการซื้อสินค้าของลูกค้าแต่ละราย";
            ws.Cells["A2"].Style.Font.Bold = true;
            ws.Cells["A2"].Style.Font.Size = 12;
            ws.Cells["A2"].Style.Font.Name = "Tahoma";
            ws.Cells["A2"].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
            ws.Cells["A2"].Style.VerticalAlignment = OfficeOpenXml.Style.ExcelVerticalAlignment.Center;

            // Filter Description
            var filterParts = new List<string>();
            if (vm.StartDate.HasValue || vm.EndDate.HasValue)
            {
                filterParts.Add($"ช่วงวันที่: {(vm.StartDate.HasValue ? vm.StartDate.Value.ToString("dd/MM/yyyy") : "-")} ถึง {(vm.EndDate.HasValue ? vm.EndDate.Value.ToString("dd/MM/yyyy") : "-")}");
            }
            else if (!string.IsNullOrEmpty(vm.SelectedMonth))
            {
                filterParts.Add($"ประจำเดือน: {vm.SelectedMonth}");
            }
            if (!string.IsNullOrEmpty(vm.SelectedSalesRep)) filterParts.Add($"ผู้แทนขาย: {vm.SelectedSalesRep}");
            if (!string.IsNullOrEmpty(vm.SelectedRegion)) filterParts.Add($"ภาค: {vm.SelectedRegion}");
            if (!string.IsNullOrEmpty(vm.SelectedProvince)) filterParts.Add($"จังหวัด: {vm.SelectedProvince}");
            if (vm.Credit.HasValue) filterParts.Add($"เครดิต: {vm.Credit} วัน");
            if (!string.IsNullOrEmpty(vm.SearchCustomerCode)) filterParts.Add($"รหัสลูกค้า: {vm.SearchCustomerCode}");
            if (!string.IsNullOrEmpty(vm.SearchCustomerName)) filterParts.Add($"ชื่อลูกค้า: {vm.SearchCustomerName}");
            if (!string.IsNullOrEmpty(vm.SearchProductCode)) filterParts.Add($"รหัสสินค้า: {vm.SearchProductCode}");

            ws.Cells["A3:J3"].Merge = true;
            ws.Cells["A3"].Value = filterParts.Count > 0 ? string.Join(" | ", filterParts) : "เงื่อนไข: ทั้งหมด";
            ws.Cells["A3"].Style.Font.Size = 9;
            ws.Cells["A3"].Style.Font.Name = "Tahoma";
            ws.Cells["A3"].Style.Font.Color.SetColor(System.Drawing.Color.DimGray);
            ws.Cells["A3"].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

            // 3. Table Headers
            var headers = new[] {
                "ลำดับ",
                "รหัสลูกค้า",
                "ชื่อลูกค้า",
                "รหัสสินค้า",
                "ชื่อสินค้า",
                "หน่วยสินค้า",
                "เครดิต (วัน)",
                "จำนวนที่ซื้อ",
                "ราคา/หน่วย",
                "จำนวนเงินรวม"
            };

            for (int col = 1; col <= headers.Length; col++)
            {
                var cell = ws.Cells[4, col];
                cell.Value = headers[col - 1];
                cell.Style.Font.Bold = true;
                cell.Style.Font.Size = 10;
                cell.Style.Font.Name = "Tahoma";
                cell.Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(5, 150, 105)); // #059669 Emerald
                cell.Style.Font.Color.SetColor(System.Drawing.Color.White);
                cell.Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;
                cell.Style.VerticalAlignment = OfficeOpenXml.Style.ExcelVerticalAlignment.Center;
                cell.Style.WrapText = true;
            }
            ws.Row(4).Height = 26;

            // 4. Data Rows
            int row = 5;
            int idx = 1;
            decimal totalQty = 0;
            decimal totalAmount = 0;

            foreach (var item in vm.Rows)
            {
                ws.Cells[row, 1].Value = idx++;
                ws.Cells[row, 1].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 2].Value = item.CustomerId;
                ws.Cells[row, 2].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 3].Value = item.CustomerName;
                ws.Cells[row, 3].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Left;

                ws.Cells[row, 4].Value = item.ProductCode;
                ws.Cells[row, 4].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 5].Value = item.ProductName;
                ws.Cells[row, 5].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Left;

                ws.Cells[row, 6].Value = item.Unit;
                ws.Cells[row, 6].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 7].Value = item.Credit > 0 ? $"{item.Credit} วัน" : "สด";
                ws.Cells[row, 7].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Center;

                ws.Cells[row, 8].Value = item.Quantity;
                ws.Cells[row, 8].Style.Numberformat.Format = "#,##0";
                ws.Cells[row, 8].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Right;
                totalQty += item.Quantity;

                ws.Cells[row, 9].Value = item.UnitPrice;
                ws.Cells[row, 9].Style.Numberformat.Format = "#,##0.00";
                ws.Cells[row, 9].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Right;

                ws.Cells[row, 10].Value = item.Amount;
                ws.Cells[row, 10].Style.Numberformat.Format = "#,##0.00";
                ws.Cells[row, 10].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Right;
                totalAmount += item.Amount;

                // Let row height auto-adjust naturally for wrapped text
                row++;
            }

            // 5. Summary Row
            ws.Cells[row, 1, row, 7].Merge = true;
            ws.Cells[row, 1].Value = $"รวมทั้งสิ้น ({vm.Rows.Count:N0} รายการ)";
            ws.Cells[row, 1].Style.Font.Bold = true;
            ws.Cells[row, 1].Style.Font.Name = "Tahoma";
            ws.Cells[row, 1].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Right;

            ws.Cells[row, 8].Value = totalQty;
            ws.Cells[row, 8].Style.Font.Bold = true;
            ws.Cells[row, 8].Style.Font.Name = "Tahoma";
            ws.Cells[row, 8].Style.Numberformat.Format = "#,##0";
            ws.Cells[row, 8].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Right;

            ws.Cells[row, 9].Value = "";

            ws.Cells[row, 10].Value = totalAmount;
            ws.Cells[row, 10].Style.Font.Bold = true;
            ws.Cells[row, 10].Style.Font.Name = "Tahoma";
            ws.Cells[row, 10].Style.Numberformat.Format = "#,##0.00";
            ws.Cells[row, 10].Style.HorizontalAlignment = OfficeOpenXml.Style.ExcelHorizontalAlignment.Right;

            ws.Row(row).Height = 24;
            ws.Cells[row, 1, row, 10].Style.Fill.PatternType = OfficeOpenXml.Style.ExcelFillStyle.Solid;
            ws.Cells[row, 1, row, 10].Style.Fill.BackgroundColor.SetColor(System.Drawing.Color.FromArgb(240, 253, 244)); // #f0fdf4
            ws.Cells[row, 1, row, 10].Style.Border.Bottom.Style = OfficeOpenXml.Style.ExcelBorderStyle.Double;

            int totalRows = row;

            // 6. Borders and Text Wrapping for ALL table cells (Crisp thin dark borders)
            var tableRange = ws.Cells[4, 1, totalRows, 10];
            tableRange.Style.Border.Top.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
            tableRange.Style.Border.Bottom.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
            tableRange.Style.Border.Left.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
            tableRange.Style.Border.Right.Style = OfficeOpenXml.Style.ExcelBorderStyle.Thin;
            tableRange.Style.Border.Top.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85)); // Crisp dark slate border
            tableRange.Style.Border.Bottom.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85));
            tableRange.Style.Border.Left.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85));
            tableRange.Style.Border.Right.Color.SetColor(System.Drawing.Color.FromArgb(51, 65, 85));

            // Wrap text & vertical center
            tableRange.Style.WrapText = true;
            tableRange.Style.VerticalAlignment = OfficeOpenXml.Style.ExcelVerticalAlignment.Center;
            tableRange.Style.Font.Name = "Tahoma";
            tableRange.Style.Font.Size = 9.5f;
            ws.Cells[4, 1, 4, 10].Style.Font.Size = 10;
            ws.Cells[4, 1, 4, 10].Style.Font.Bold = true;
            ws.Cells[row, 1, row, 10].Style.Font.Bold = true;

            // 7. Column Widths tailored for A4 Landscape with neat text wrapping
            ws.Column(1).Width = 6;   // ลำดับ
            ws.Column(2).Width = 13;  // รหัสลูกค้า
            ws.Column(3).Width = 28;  // ชื่อลูกค้า (Wrap)
            ws.Column(4).Width = 13;  // รหัสสินค้า
            ws.Column(5).Width = 32;  // ชื่อสินค้า (Wrap)
            ws.Column(6).Width = 10;  // หน่วยสินค้า
            ws.Column(7).Width = 10;  // เครดิต
            ws.Column(8).Width = 13;  // จำนวนที่ซื้อ
            ws.Column(9).Width = 13;  // ราคา/หน่วย
            ws.Column(10).Width = 16; // จำนวนเงินรวม

            return await pkg.GetAsByteArrayAsync();
        }

        public async Task<CustomerPurchaseSummaryViewModel> GetCustomerPurchaseSummaryAsync(
            string? selectedRep = null, 
            DateTime? startDate = null,
            DateTime? endDate = null,
            int? credit = null,
            string? userSalesRepCode = null,
            string? userFullName = null,
            string? username = null,
            string? searchCustomerCode = null,
            string? searchCustomerName = null,
            string? searchProductCode = null,
            string? selectedMonth = null,
            string? region = null,
            string? province = null,
            string? userAllowedRegion = null,
            string? userAllowedProvinces = null,
            bool isRestricted = false,
            string? userAllowedDistricts = null,
            string? month25 = null)
        {
            var availableMonths25 = BuildMonth25Options();
            var (effStartDate, effEndDate, selectedM25) = ResolveMonth25Dates(month25, startDate, endDate, availableMonths25);
            var areaScope = RegionHelper.ResolveAreaFilter(isRestricted, userAllowedRegion, userAllowedProvinces, region, province);

            var allDbReps = _cache != null
                ? await SalesRepHelper.GetAllKnownSalesRepsAsync(_db, _cache)
                : await _db.SalesBills.Where(b => !b.IsCancelled && b.SalesRep != null && b.SalesRep != "").Select(b => b.SalesRep).Distinct().OrderBy(x => x).ToListAsync();
            allDbReps = allDbReps.Where(r => !SalesRepHelper.IsCode(r)).ToList();

            var vm = new CustomerPurchaseSummaryViewModel
            {
                MonthKeys = StandardMonthsMap.Keys.ToList(),
                Months = StandardMonthsMap.Values.ToList(),
                SelectedMonth = selectedMonth ?? "",
                SelectedMonth25 = selectedM25,
                AvailableMonths25 = availableMonths25,
                StartDate = effStartDate,
                EndDate = effEndDate,
                Credit = credit,
                SelectedRegion = areaScope.SelectedRegion,
                SelectedProvince = areaScope.SelectedProvince,
                AvailableRegions = areaScope.AvailableRegions,
                AvailableProvinces = areaScope.AvailableProvinces,
                HasRegionRestriction = areaScope.HasRegionRestriction,
                HasProvinceRestriction = areaScope.HasProvinceRestriction,
                RegionProvincesMap = areaScope.RegionProvincesMap,
                IsRestricted = isRestricted
            };

            // Query SalesBillItems directly (Price > 0 excludes free/bonus items, exclude cancelled bills)
            var itemQuery = _db.SalesBillItems
                .Include(i => i.SalesBill)
                .Where(i => i.Price > 0 && !i.SalesBill.IsCancelled)
                .AsQueryable();

            // Apply area filter
            itemQuery = RegionHelper.ApplySalesBillItemAreaFilter(itemQuery, areaScope);

            if (isRestricted && !string.IsNullOrEmpty(userAllowedDistricts))
            {
                var rawDist = userAllowedDistricts.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(d => d.Trim());
                var allowedDistList = RegionHelper.ExpandDistrictVariants(rawDist);
                if (allowedDistList != null && allowedDistList.Count > 0)
                {
                    itemQuery = itemQuery.Where(i => allowedDistList.Contains(i.SalesBill.District));
                }
            }

            bool isRestrictedRep = isRestricted && !string.IsNullOrWhiteSpace(userSalesRepCode);
            var (filterReps, selectedRepForUi, _) = SalesRepHelper.ResolveFilter(
                isRestrictedRep, userSalesRepCode, selectedRep, allDbReps);

            var assignedReps = isRestrictedRep
                ? SalesRepHelper.GetAssignedSalesReps(userSalesRepCode!, allDbReps)
                : allDbReps;

            vm.SalesReps = assignedReps;
            vm.SelectedSalesRep = selectedRepForUi ?? "";

            itemQuery = ModernTradeScopeHelper.ApplySalesBillItemScope(itemQuery, username, filterReps);

            if (effStartDate.HasValue)
            {
                var sDate = effStartDate.Value.Date;
                itemQuery = itemQuery.Where(i => i.SalesBill.BillDate >= sDate);
            }
            if (effEndDate.HasValue)
            {
                var eDate = effEndDate.Value.Date.AddDays(1).AddTicks(-1);
                itemQuery = itemQuery.Where(i => i.SalesBill.BillDate <= eDate);
            }
            if (credit.HasValue)
            {
                itemQuery = itemQuery.Where(i => i.SalesBill.Credit == credit.Value);
            }
            if (!effStartDate.HasValue && !effEndDate.HasValue && !string.IsNullOrEmpty(selectedMonth))
            {
                if (DateTime.TryParse(selectedMonth + "-01", out var mDate))
                {
                    var startOfMonth = new DateTime(mDate.Year, mDate.Month, 1);
                    var endOfMonth = startOfMonth.AddMonths(1);
                    itemQuery = itemQuery.Where(i => i.SalesBill.SourceMonth == selectedMonth ||
                        (i.SalesBill.BillDate >= startOfMonth && i.SalesBill.BillDate < endOfMonth));
                }
                else
                {
                    itemQuery = itemQuery.Where(i => i.SalesBill.SourceMonth == selectedMonth);
                }
            }
            
            // Apply new search filters
            itemQuery = ApplyMultiPatternILikeFilter(itemQuery, searchCustomerCode, isProductCode: false);
            if (!string.IsNullOrWhiteSpace(searchCustomerName))
            {
                var name = searchCustomerName.Trim();
                itemQuery = itemQuery.Where(i => EF.Functions.ILike(i.SalesBill.CustomerName ?? "", "%" + name + "%"));
            }
            itemQuery = ApplyMultiPatternILikeFilter(itemQuery, searchProductCode, isProductCode: true);

            var allItems = await itemQuery.AsNoTracking().Select(i => new {
                CustomerId = i.SalesBill.CustomerCode ?? "",
                CustomerName = i.SalesBill.CustomerName ?? "",
                ProductCode = i.ProductCode ?? "",
                ProductName = i.ProductName ?? "",
                Unit = i.Unit,
                Price = i.Price,
                Qty = i.Qty,
                Credit = i.SalesBill.Credit,
                Amount = i.Amount
            }).ToListAsync();
            
            // All customers for autocomplete (cached in memory)
            if (_cache != null)
            {
                vm.AllCustomers = await _cache.GetOrCreateAsync("all_customers_dropdown_cache", async entry =>
                {
                    entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(2);
                    var custs = await _db.Customers.AsNoTracking()
                        .Where(c => !string.IsNullOrEmpty(c.CustomerCode) && !string.IsNullOrEmpty(c.Name))
                        .OrderBy(c => c.Name)
                        .Select(c => new { c.CustomerCode, c.Name })
                        .ToListAsync();
                    return custs.Select(x => (x.CustomerCode ?? "", x.Name ?? "")).ToList();
                }) ?? new List<(string, string)>();
            }
            else
            {
                var custs = await _db.Customers.AsNoTracking()
                    .Where(c => !string.IsNullOrEmpty(c.CustomerCode) && !string.IsNullOrEmpty(c.Name))
                    .OrderBy(c => c.Name)
                    .Select(c => new { c.CustomerCode, c.Name })
                    .ToListAsync();
                vm.AllCustomers = custs.Select(x => (x.CustomerCode ?? "", x.Name ?? "")).ToList();
            }

            // Set search fields in VM
            vm.SearchCustomerCode = searchCustomerCode ?? "";
            vm.SearchCustomerName = searchCustomerName ?? "";
            vm.SearchProductCode = searchProductCode ?? "";

            // Group by Customer + Product + UnitPrice + Credit (price and credit split logic)
            vm.Rows = allItems
                .GroupBy(x => new {
                    CustomerId = x.CustomerId,
                    CustomerName = x.CustomerName,
                    ProductCode = x.ProductCode,
                    ProductName = x.ProductName,
                    Unit = ProductCatalogService.GetUnit(x.ProductCode, x.ProductName, x.Unit),
                    UnitPrice = x.Price,
                    Credit = x.Credit
                })
                .Select(g => new CustomerPurchaseSummaryRow {
                    CustomerId = g.Key.CustomerId,
                    CustomerName = g.Key.CustomerName,
                    ProductCode = g.Key.ProductCode,
                    ProductName = g.Key.ProductName,
                    Credit = g.Key.Credit,
                    Unit = g.Key.Unit,
                    UnitPrice = g.Key.UnitPrice,
                    Quantity = g.Sum(x => x.Qty),
                    Amount = g.Sum(x => x.Amount > 0 ? x.Amount : (x.Qty * x.Price))
                })
                .OrderBy(r => r.CustomerId).ThenBy(r => r.ProductCode).ThenBy(r => r.UnitPrice)
                .ToList();

            return vm;
        }
    }

    public class CustomerProductViewModel
    {
        public string? SearchQuery { get; set; }
        public string? SelectedRep { get; set; }
        public string? SelectedMonth { get; set; }
        public string SelectedMonth25 { get; set; } = "";
        public List<Month25Option> AvailableMonths25 { get; set; } = new();
        public DateTime? SelectedDate { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int? Credit { get; set; }
        public List<string> AllReps { get; set; } = new();
        public Dictionary<string, string> AllMonths { get; set; } = new();
        public List<CustomerProductItem> Items { get; set; } = new();

        // Area Filter Properties
        public string? SelectedRegion { get; set; }
        public string? SelectedProvince { get; set; }
        public string? SelectedDistrict { get; set; }
        public List<string> AvailableRegions { get; set; } = new();
        public List<string> AvailableProvinces { get; set; } = new();
        public bool HasRegionRestriction { get; set; }
        public bool HasProvinceRestriction { get; set; }
        public Dictionary<string, List<string>> RegionProvincesMap { get; set; } = new();
        public Dictionary<string, List<string>> ProvinceDistricts { get; set; } = new();
        public bool IsRestricted { get; set; }
    }

    public class CustomerProductItem
    {
        public string Month { get; set; } = "";
        public string CustomerCode { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string SalesRep { get; set; } = "";
        public string Province { get; set; } = "";
        public string District { get; set; } = "";
        public string ProductCode { get; set; } = "";
        public string ProductName { get; set; } = "";
        public decimal Price { get; set; }
        public int Credit { get; set; }
        public decimal Qty { get; set; }
        public string Unit { get; set; } = "";
        public decimal TotalAmount { get; set; }
    }
    public class CustomerPurchaseSummaryRow
    {
        public string CustomerId { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public string ProductCode { get; set; } = "";
        public string ProductName { get; set; } = "";
        public int Credit { get; set; }
        public decimal Quantity { get; set; }
        public string Unit { get; set; } = "";
        public decimal UnitPrice { get; set; }
        public decimal Amount { get; set; }
    }

    public class CustomerPurchaseSummaryViewModel
    {
        public List<string> Months { get; set; } = new();
        public List<string> MonthKeys { get; set; } = new();
        public List<string> SalesReps { get; set; } = new();
        public string SelectedMonth { get; set; } = "";
        public string SelectedMonth25 { get; set; } = "";
        public List<Month25Option> AvailableMonths25 { get; set; } = new();
        public string SelectedSalesRep { get; set; } = "";
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int? Credit { get; set; }
        public List<CustomerPurchaseSummaryRow> Rows { get; set; } = new();
        
        // New search filters
        public string SearchCustomerCode { get; set; } = "";
        public string SearchCustomerName { get; set; } = "";
        public string SearchProductCode { get; set; } = "";
        
        // For autocomplete
        public List<(string Code, string Name)> AllCustomers { get; set; } = new();

        // Area Filter Properties
        public string? SelectedRegion { get; set; }
        public string? SelectedProvince { get; set; }
        public List<string> AvailableRegions { get; set; } = new();
        public List<string> AvailableProvinces { get; set; } = new();
        public bool HasRegionRestriction { get; set; }
        public bool HasProvinceRestriction { get; set; }
        public Dictionary<string, List<string>> RegionProvincesMap { get; set; } = new();
        public bool IsRestricted { get; set; }
    }
}












