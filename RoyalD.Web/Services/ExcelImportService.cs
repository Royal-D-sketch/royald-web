using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using RoyalD.Web.Models;

namespace RoyalD.Web.Services
{
    public class ExcelImportService
    {
        private readonly AppDbContext _db;
        private readonly ILogger<ExcelImportService> _logger;

        public ExcelImportService(AppDbContext db, ILogger<ExcelImportService> logger)
        {
            _db = db;
            _logger = logger;
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        }

        // ==========================================
        // 1. DATA CLEANSING & PARSING FOR SALES BILLS
        // ==========================================
        public static List<BillPreviewItem> CleanAndParseSalesBills(DataTable tbl, out DateTime maxDate)
        {
            maxDate = DateTime.MinValue;
            var list = new List<BillPreviewItem>();
            if (tbl == null || tbl.Rows.Count < 2) return list;

            BillPreviewItem? currentBill = null;
            var subtotalKeywords = new[] { "รวมทั้งสิ้น", "ยอดคงเหลือ", "VAT.=", "รวม....", "ส่วนลด", "ยอดรวม", "รวมทั้งหมด", "ยอดรวมทั้งสิ้น", "ยอดสุทธิ" };

            for (int r = 0; r < tbl.Rows.Count; r++)
            {
                var row = tbl.Rows[r];
                string c0 = tbl.Columns.Count > 0 ? row[0]?.ToString()?.Trim() ?? "" : "";
                string fullRow = string.Join(" ", row.ItemArray.Select(x => x?.ToString()?.Trim() ?? "")).Trim();

                if (string.IsNullOrWhiteSpace(fullRow)) continue;

                // 1. Skip CD Page Header & Report Footer Rows
                if (fullRow.Contains("รายละเอียด บิลขาย") || fullRow.Contains("Royal-D (Thailand)") ||
                    fullRow.Contains("รหัส-ชื่อสินค้า") || (fullRow.Contains("บิล") && fullRow.Contains("รหัสลูกค้า")) ||
                    fullRow.Contains("<<end of report>>", StringComparison.OrdinalIgnoreCase) ||
                    fullRow.Contains("page :", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                // 2. Detect & Discard Summary Rows (extract total if available)
                bool isSummary = false;
                foreach (var kw in subtotalKeywords)
                {
                    if (fullRow.Contains(kw))
                    {
                        isSummary = true;
                        if (kw.Contains("รวมทั้งสิ้น") && currentBill != null && currentBill.TotalAmount == 0 && !fullRow.Contains("*****") && !fullRow.Contains("รวมตาม"))
                        {
                            for (int c = tbl.Columns.Count - 1; c >= 0; c--)
                            {
                                decimal amt = ParseDecimal(row[c]?.ToString());
                                if (amt > 0)
                                {
                                    currentBill.TotalAmount = amt;
                                    break;
                                }
                            }
                        }
                        break;
                    }
                }
                if (isSummary) continue;

                // 3. Detect Bill Header Row (e.g. R153342, 630/31465, SO..., IV...)
                bool startsWithR = c0.StartsWith("R", StringComparison.OrdinalIgnoreCase);
                bool startsWithSO = c0.StartsWith("SO", StringComparison.OrdinalIgnoreCase);
                bool startsWithIV = c0.StartsWith("IV", StringComparison.OrdinalIgnoreCase);
                bool isSlashBill = c0.Length > 0 && char.IsDigit(c0[0]) && c0.Contains("/") && c0.Split('/').Length == 2 && c0.Length < 25;
                bool isHeader = (startsWithR || startsWithSO || startsWithIV || isSlashBill) &&
                                tbl.Columns.Count > 1 && !string.IsNullOrWhiteSpace(row[1]?.ToString());

                if (isHeader)
                {
                    if (currentBill != null && !string.IsNullOrEmpty(currentBill.BillNo))
                    {
                        if (currentBill.TotalAmount == 0 && currentBill.Items.Count > 0)
                            currentBill.TotalAmount = currentBill.Items.Sum(i => i.Amount);
                        currentBill.ItemCount = currentBill.Items.Count;
                        list.Add(currentBill);
                    }

                    var billDate = ParseThaiDate(tbl.Columns.Count > 1 ? row[1] : null);
                    if (billDate != DateTime.MinValue && billDate.Year >= 2000 && billDate.Year <= 2100)
                    {
                        if (billDate > maxDate) maxDate = billDate;
                    }

                    // Extract Credit Terms (shifted across col 9, 10, 11)
                    int cr10 = tbl.Columns.Count > 10 ? ParseInt(row[10]?.ToString()) : 0;
                    int cr9 = tbl.Columns.Count > 9 ? ParseInt(row[9]?.ToString()) : 0;
                    int cr11 = tbl.Columns.Count > 11 ? ParseInt(row[11]?.ToString()) : 0;
                    int credit = cr10 > 0 ? cr10 : (cr9 > 0 ? cr9 : cr11);

                    string rep = "";
                    if (tbl.Columns.Count > 16 && !string.IsNullOrWhiteSpace(row[16]?.ToString()))
                        rep = row[16].ToString()!.Trim();
                    else if (tbl.Columns.Count > 15 && !string.IsNullOrWhiteSpace(row[15]?.ToString()))
                        rep = row[15].ToString()!.Trim();

                    var rawCustName = tbl.Columns.Count > 4 ? row[4]?.ToString()?.Trim() ?? "" : "";
                    currentBill = new BillPreviewItem
                    {
                        BillNo = c0,
                        BillDate = billDate == DateTime.MinValue ? DateTime.Today : billDate,
                        CustomerCode = tbl.Columns.Count > 2 ? row[2]?.ToString()?.Trim() ?? "" : "",
                        PoNumber = tbl.Columns.Count > 3 ? row[3]?.ToString()?.Trim() ?? "" : "",
                        CustomerName = rawCustName.Length > 200 ? rawCustName.Substring(0, 200) : rawCustName,
                        District = tbl.Columns.Count > 6 ? row[6]?.ToString()?.Trim() ?? "" : "",
                        Province = tbl.Columns.Count > 8 ? row[8]?.ToString()?.Trim() ?? "" : "",
                        Credit = credit,
                        SalesRep = rep,
                        Items = new List<SalesBillItem>()
                    };

                    // Check next row for Phone Number
                    if (r + 1 < tbl.Rows.Count)
                    {
                        var nextRow = tbl.Rows[r + 1];
                        for (int c = 0; c < tbl.Columns.Count; c++)
                        {
                            var v = nextRow[c]?.ToString()?.Trim() ?? "";
                            if (v.Contains("โทร") || v.Contains("โ.") || v.StartsWith("Tel", StringComparison.OrdinalIgnoreCase))
                            {
                                currentBill.Phone = v.Replace("โทร.", "").Replace("โทร", "").Replace("โ.", "").Replace("Tel.", "").Replace("Tel", "").Trim();
                                break;
                            }
                        }
                    }
                    continue;
                }

                // 4. Product Item Row
                if (currentBill != null && !string.IsNullOrWhiteSpace(c0) &&
                    !c0.StartsWith("S/N", StringComparison.OrdinalIgnoreCase) &&
                    !c0.StartsWith("โทร", StringComparison.OrdinalIgnoreCase) &&
                    !c0.StartsWith("โ.", StringComparison.OrdinalIgnoreCase) &&
                    !c0.StartsWith("Tel", StringComparison.OrdinalIgnoreCase))
                {
                    string rawProd = c0.Replace((char)160, ' ').Trim();
                    string prodCode = "";
                    string prodName = rawProd;
                    var parts = rawProd.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length > 1 && parts[0].Any(char.IsDigit))
                    {
                        prodCode = parts[0].Trim();
                        prodName = parts[1].Trim();
                    }

                    decimal qty = 0, price = 0, discount = 0, amt = 0;
                    string unit = "";

                    int lastIdx = -1;
                    for (int i = tbl.Columns.Count - 1; i >= 1; i--)
                    {
                        if (!string.IsNullOrWhiteSpace(row[i]?.ToString()))
                        {
                            lastIdx = i;
                            break;
                        }
                    }

                    if (lastIdx >= 4)
                    {
                        amt = ParseDecimal(row[lastIdx]?.ToString());
                        string rawDisc = row[lastIdx - 1]?.ToString()?.Trim() ?? "";
                        discount = rawDisc.EndsWith("%") ? ParseDecimal(rawDisc.Replace("%", "")) : ParseDecimal(rawDisc);
                        price = ParseDecimal(row[lastIdx - 2]?.ToString());
                        unit = row[lastIdx - 3]?.ToString()?.Trim() ?? "";
                        qty = ParseDecimal(row[lastIdx - 4]?.ToString());
                    }
                    else if (lastIdx >= 1)
                    {
                        for (int i = 1; i <= lastIdx; i++)
                        {
                            var val = row[i]?.ToString()?.Trim() ?? "";
                            if (string.IsNullOrEmpty(val)) continue;
                            if (qty == 0 && decimal.TryParse(val.Replace(",", ""), out decimal q) && q > 0)
                                qty = q;
                            else if (string.IsNullOrEmpty(unit) && !decimal.TryParse(val.Replace(",", ""), out _))
                                unit = val;
                            else if (price == 0 && decimal.TryParse(val.Replace(",", ""), out decimal p))
                                price = p;
                            else if (amt == 0 && decimal.TryParse(val.Replace(",", ""), out decimal a))
                                amt = a;
                        }
                    }

                    if (qty > 0 && price == 0 && amt > 0) price = Math.Round(amt / qty, 2);
                    if (qty == 0 && price > 0 && amt > 0) qty = Math.Round(amt / price, 2);
                    if (amt == 0 && qty > 0 && price > 0) amt = Math.Round(qty * price, 2);

                    if (qty > 0 && !rawProd.Contains("0:00:00", StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(rawProd, @"^\d{1,2}/\d{1,2}/\d{2,4}(\s|$)"))
                    {
                        currentBill.Items.Add(new SalesBillItem
                        {
                            BillNo = currentBill.BillNo,
                            ProductCode = prodCode.Length > 50 ? prodCode.Substring(0, 50) : prodCode,
                            ProductName = prodName.Length > 200 ? prodName.Substring(0, 200) : prodName,
                            Qty = qty,
                            Unit = unit.Length > 30 ? unit.Substring(0, 30) : unit,
                            Price = price,
                            Discount = discount,
                            Amount = amt
                        });
                    }
                }
            }

            if (currentBill != null && !string.IsNullOrEmpty(currentBill.BillNo))
            {
                if (currentBill.TotalAmount == 0 && currentBill.Items.Count > 0)
                    currentBill.TotalAmount = currentBill.Items.Sum(i => i.Amount);
                currentBill.ItemCount = currentBill.Items.Count;
                list.Add(currentBill);
            }

            return list;
        }

        // ==========================================
        // 2. DATA CLEANSING & PARSING FOR DEBTORS
        // ==========================================
        public static List<OutstandingDebt> CleanAndParseDebtors(DataTable tbl, out DateTime maxDate)
        {
            maxDate = DateTime.MinValue;
            var list = new List<OutstandingDebt>();
            if (tbl == null || tbl.Rows.Count < 2) return list;

            int headerRow = -1;
            for (int r = 0; r < Math.Min(15, tbl.Rows.Count); r++)
            {
                string full = string.Join(" ", tbl.Rows[r].ItemArray.Select(x => x?.ToString()?.Trim() ?? "")).Trim();
                if (full.Contains("รหัสลูกค้า") || full.Contains("บิล") || (full.Contains("ชื่อ") && full.Contains("จำนวนเงิน")))
                {
                    headerRow = r;
                    break;
                }
            }
            if (headerRow < 0) headerRow = 3;

            string currentCustCode = "", currentCustName = "", currentDistrict = "", currentProvince = "", currentSalesRep = "";

            for (int r = headerRow + 1; r < tbl.Rows.Count; r++)
            {
                var row = tbl.Rows[r];
                string fullRow = string.Join(" ", row.ItemArray.Select(x => x?.ToString()?.Trim() ?? "")).Trim();
                if (string.IsNullOrWhiteSpace(fullRow)) continue;

                // Discard page headers & subtotal summary lines
                if (fullRow.Contains("รายงานลูกหนี้") || fullRow.Contains("Royal-D") || fullRow.Contains("รหัสลูกค้า") ||
                    fullRow.Contains("ยอดรวม") || fullRow.Contains("รวมทั้งหมด") || fullRow.Contains("รวมทั้งสิ้น") || fullRow.Contains("ยอดรวมตาม"))
                {
                    continue;
                }

                string col0 = tbl.Columns.Count > 0 ? row[0]?.ToString()?.Trim() ?? "" : "";
                string col1 = tbl.Columns.Count > 1 ? row[1]?.ToString()?.Trim() ?? "" : "";

                // Propagate customer info across merged/blank cells (when col0 is customer code, not a bill)
                if (!string.IsNullOrEmpty(col0) && !col0.Contains("/") && !col0.StartsWith("R", StringComparison.OrdinalIgnoreCase) && !col0.StartsWith("CN", StringComparison.OrdinalIgnoreCase))
                {
                    currentCustCode = col0;
                    currentCustName = col1;

                    string dynDist = "", dynProv = "", dynRep = "";
                    var strParts = new List<string>();
                    for (int i = 2; i < tbl.Columns.Count; i++)
                    {
                        var v = row[i]?.ToString()?.Trim();
                        if (!string.IsNullOrWhiteSpace(v) && !decimal.TryParse(v.Replace(",", ""), out _) && !DateTime.TryParse(v, out _) && !v.Contains("/"))
                        {
                            strParts.Add(v);
                        }
                    }
                    if (strParts.Count > 0) dynRep = strParts.Last();
                    if (strParts.Count >= 3) { dynDist = strParts[0]; dynProv = strParts[1]; }
                    else if (strParts.Count == 2)
                    {
                        if (strParts[0].Contains("จ.") || strParts[0].Contains("กรุงเทพ")) dynProv = strParts[0];
                        else dynDist = strParts[0];
                    }

                    if (tbl.Columns.Count > 5 && !string.IsNullOrWhiteSpace(row[5]?.ToString())) currentDistrict = row[5].ToString()!.Trim();
                    else if (!string.IsNullOrEmpty(dynDist)) currentDistrict = dynDist;

                    if (tbl.Columns.Count > 6 && !string.IsNullOrWhiteSpace(row[6]?.ToString())) currentProvince = row[6].ToString()!.Trim();
                    else if (!string.IsNullOrEmpty(dynProv)) currentProvince = dynProv;

                    if (tbl.Columns.Count > 12 && !string.IsNullOrWhiteSpace(row[12]?.ToString())) currentSalesRep = row[12].ToString()!.Trim();
                    else if (!string.IsNullOrEmpty(dynRep)) currentSalesRep = dynRep;
                }

                // Locate bill number and its column index
                string billNo = "";
                int billColIdx = -1;

                if (tbl.Columns.Count > 7 && !string.IsNullOrWhiteSpace(row[7]?.ToString()))
                {
                    string v7 = row[7].ToString()!.Trim();
                    if (v7.StartsWith("#") || v7.Contains("/") || v7.StartsWith("R", StringComparison.OrdinalIgnoreCase) || v7.StartsWith("CN", StringComparison.OrdinalIgnoreCase) || v7.StartsWith("SO", StringComparison.OrdinalIgnoreCase) || v7.StartsWith("IV", StringComparison.OrdinalIgnoreCase) || v7.StartsWith("DN", StringComparison.OrdinalIgnoreCase))
                    {
                        billNo = v7;
                        billColIdx = 7;
                    }
                }

                if (string.IsNullOrEmpty(billNo))
                {
                    for (int c = 0; c < tbl.Columns.Count; c++)
                    {
                        var v = row[c]?.ToString()?.Trim() ?? "";
                        if (string.IsNullOrEmpty(v)) continue;
                        if (v.StartsWith("#") || v.StartsWith("R", StringComparison.OrdinalIgnoreCase) || v.StartsWith("CN", StringComparison.OrdinalIgnoreCase) || v.StartsWith("SO", StringComparison.OrdinalIgnoreCase) || v.StartsWith("IV", StringComparison.OrdinalIgnoreCase) || v.StartsWith("DN", StringComparison.OrdinalIgnoreCase) || (v.Contains("/") && v.Split('/').Length == 2 && v.Length < 25 && !string.IsNullOrWhiteSpace(v.Replace("/", ""))))
                        {
                            billNo = v;
                            billColIdx = c;
                            break;
                        }
                    }
                }

                if (string.IsNullOrEmpty(billNo) || billColIdx < 0) continue;

                // Parse bill details strictly AFTER billColIdx to never mistake customer code for amount
                DateTime billDate = DateTime.MinValue;
                DateTime dueDate = DateTime.MinValue;
                decimal amount = 0;
                int credit = 0;
                string rep = currentSalesRep;

                if (billColIdx == 7 && tbl.Columns.Count >= 12)
                {
                    billDate = ParseThaiDate(row[8]);
                    dueDate = ParseThaiDate(row[9]);
                    amount = ParseDecimal(row[10]?.ToString());
                    credit = ParseInt(row[11]?.ToString());
                    if (tbl.Columns.Count > 12 && !string.IsNullOrWhiteSpace(row[12]?.ToString()))
                        rep = row[12].ToString()!.Trim();
                }
                else
                {
                    for (int c = billColIdx + 1; c < tbl.Columns.Count; c++)
                    {
                        var v = row[c]?.ToString()?.Trim() ?? "";
                        if (string.IsNullOrEmpty(v)) continue;

                        var dt = ParseThaiDate(row[c]);
                        if (dt != DateTime.MinValue && dt.Year >= 2000 && dt.Year <= 2100)
                        {
                            if (billDate == DateTime.MinValue)
                                billDate = dt;
                            else if (dueDate == DateTime.MinValue)
                                dueDate = dt;
                            continue;
                        }

                        if (decimal.TryParse(v.Replace(",", ""), out decimal num))
                        {
                            if (amount == 0 && (v.Contains(".") || num > 365 || num < 0))
                                amount = num;
                            else if (credit == 0 && num > 0 && num <= 365 && !v.Contains("."))
                                credit = (int)num;
                            else if (amount == 0)
                                amount = num;
                        }
                        else if (!string.IsNullOrEmpty(v) && v.Length > 1 && !v.Contains("/"))
                        {
                            rep = v;
                        }
                    }
                }

                if (!string.IsNullOrEmpty(billNo) && amount != 0)
                {
                    if (billDate != DateTime.MinValue && billDate.Year >= 2000 && billDate.Year <= 2100)
                    {
                        if (billDate > maxDate) maxDate = billDate;
                    }

                    bool isReturnedCheque = billNo.TrimStart().StartsWith("#");
                    var effectiveBillDate = billDate == DateTime.MinValue ? DateTime.Today : billDate;
                    var effectiveCredit = isReturnedCheque ? 0 : credit;
                    var effectiveDueDate = dueDate == DateTime.MinValue
                        ? (effectiveCredit > 0 ? effectiveBillDate.AddDays(effectiveCredit) : effectiveBillDate)
                        : dueDate;

                    list.Add(new OutstandingDebt
                    {
                        CustomerCode = currentCustCode.Length > 20 ? currentCustCode.Substring(0, 20) : currentCustCode,
                        CustomerName = currentCustName.Length > 200 ? currentCustName.Substring(0, 200) : currentCustName,
                        District = currentDistrict.Length > 200 ? currentDistrict.Substring(0, 200) : currentDistrict,
                        Province = currentProvince.Length > 200 ? currentProvince.Substring(0, 200) : currentProvince,
                        BillNo = billNo.Length > 200 ? billNo.Substring(0, 200) : billNo,
                        BillDate = effectiveBillDate,
                        DueDate = effectiveDueDate,
                        OriginalAmount = amount,
                        RemainingAmount = amount,
                        Credit = effectiveCredit,
                        SalesRep = string.IsNullOrEmpty(rep) ? currentSalesRep : rep,
                        Note = isReturnedCheque ? "เช็คคืน" : "",
                        Status = DebtStatus.Outstanding
                    });
                }
            }

            return list;
        }

        // ==========================================
        // 3. DATA CLEANSING & PARSING FOR RECEIPTS
        // ==========================================
        public static List<ReceiptPreviewRow> CleanAndParseReceipts(DataTable tbl, out DateTime maxDate)
        {
            maxDate = DateTime.MinValue;
            var list = new List<ReceiptPreviewRow>();
            if (tbl == null || tbl.Rows.Count < 2) return list;

            int headerRow = -1;
            for (int r = 0; r < Math.Min(15, tbl.Rows.Count); r++)
            {
                string full = string.Join(" ", tbl.Rows[r].ItemArray.Select(x => x?.ToString()?.Trim() ?? "")).Trim();
                if (full.Contains("ใบเสร็จ") || full.Contains("วันที่รับเงิน") || (full.Contains("บิล") && full.Contains("จำนวนเงิน")))
                {
                    headerRow = r;
                    break;
                }
            }
            if (headerRow < 0) headerRow = 3;

            string currentReceiptNo = "";
            DateTime currentReceiptDate = DateTime.MinValue;
            string currentReceiptDateStr = "";
            string currentCustCode = "";

            for (int r = headerRow + 1; r < tbl.Rows.Count; r++)
            {
                var row = tbl.Rows[r];
                string fullRow = string.Join(" ", row.ItemArray.Select(x => x?.ToString()?.Trim() ?? "")).Trim();
                if (string.IsNullOrWhiteSpace(fullRow)) continue;

                // Discard page headers & subtotal summary lines
                if (fullRow.Contains("สรุปการชำระเงิน") || fullRow.Contains("Royal-D") || fullRow.Contains("วันที่รับเงิน") ||
                    fullRow.Contains("ยอดรวม") || fullRow.Contains("รวมทั้งหมด") || fullRow.Contains("รวมทั้งสิ้น") ||
                    fullRow.Contains("Page :", StringComparison.OrdinalIgnoreCase) ||
                    fullRow.Contains("<<end of report>>", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string colDate = tbl.Columns.Count > 0 ? row[0]?.ToString()?.Trim() ?? "" : "";
                if (string.Equals(colDate, "รวม", StringComparison.OrdinalIgnoreCase)) continue;
                string colReceipt = tbl.Columns.Count > 1 ? row[1]?.ToString()?.Trim() ?? "" : "";
                string colBill = tbl.Columns.Count > 2 ? row[2]?.ToString()?.Trim() ?? "" : "";
                string colCust = tbl.Columns.Count > 3 ? row[3]?.ToString()?.Trim() ?? "" : "";
                string colAmt = tbl.Columns.Count > 7 ? row[7]?.ToString()?.Trim() ?? "" : "";

                var dt = ParseThaiDate(tbl.Columns.Count > 0 ? row[0] : null);
                if (dt != DateTime.MinValue && dt.Year >= 2000 && dt.Year <= 2100)
                {
                    currentReceiptDate = dt;
                    currentReceiptDateStr = dt.ToString("dd/MM/yyyy");
                    if (currentReceiptDate > maxDate) maxDate = currentReceiptDate;
                }

                if (!string.IsNullOrEmpty(colReceipt)) currentReceiptNo = colReceipt;
                if (!string.IsNullOrEmpty(colCust)) currentCustCode = colCust;

                // Extract clean Bill No (strip `#` characters)
                string billNo = colBill.Replace("#", "").Trim();
                decimal amt = ParseDecimal(colAmt);

                if (!string.IsNullOrEmpty(billNo) && !string.IsNullOrEmpty(currentReceiptNo))
                {
                    list.Add(new ReceiptPreviewRow
                    {
                        ReceiptNo = currentReceiptNo,
                        ReceiptDate = currentReceiptDate == DateTime.MinValue ? DateTime.Today : currentReceiptDate,
                        ReceiptDateStr = currentReceiptDateStr,
                        BillNo = billNo,
                        CustomerCode = currentCustCode,
                        Amount = amt
                    });
                }
            }

            return list;
        }

        // ==========================================
        // 4. DATA CLEANSING & PARSING FOR CUSTOMERS
        // ==========================================
        public static List<Customer> CleanAndParseCustomers(DataTable tbl)
        {
            var list = new List<Customer>();
            if (tbl == null || tbl.Rows.Count < 2) return list;

            int headerRow = -1;
            for (int r = 0; r < Math.Min(15, tbl.Rows.Count); r++)
            {
                string full = string.Join(" ", tbl.Rows[r].ItemArray.Select(x => x?.ToString()?.Trim() ?? "")).Trim();
                if (full.Contains("รหัส") && (full.Contains("ชื่อ") || full.Contains("ที่อยู่")))
                {
                    headerRow = r;
                    break;
                }
            }
            if (headerRow < 0) headerRow = 4;

            Customer? currentCust = null;

            for (int r = headerRow + 1; r < tbl.Rows.Count; r++)
            {
                var row = tbl.Rows[r];
                string fullRow = string.Join(" ", row.ItemArray.Select(x => x?.ToString()?.Trim() ?? "")).Trim();
                if (string.IsNullOrWhiteSpace(fullRow)) continue;

                if (fullRow.Contains("รายละเอียดลูกค้า") || fullRow.Contains("Royal-D") || fullRow.Contains("ประเภท") || fullRow.Contains("โดย ART"))
                    continue;

                string col0 = tbl.Columns.Count > 0 ? row[0]?.ToString()?.Trim() ?? "" : "";
                string col1 = tbl.Columns.Count > 1 ? row[1]?.ToString()?.Trim() ?? "" : "";
                string col2 = tbl.Columns.Count > 2 ? row[2]?.ToString()?.Trim() ?? "" : "";
                string col3 = tbl.Columns.Count > 3 ? row[3]?.ToString()?.Trim() ?? "" : "";
                string col4 = tbl.Columns.Count > 4 ? row[4]?.ToString()?.Trim() ?? "" : "";
                string col5 = tbl.Columns.Count > 5 ? row[5]?.ToString()?.Trim() ?? "" : "";

                if (!string.IsNullOrEmpty(col0) && !col0.StartsWith("รหัส"))
                {
                    if (string.IsNullOrWhiteSpace(col1) ||
                        col0.Contains("<<") || col0.Contains(">>") ||
                        col0.Contains("end of report", StringComparison.OrdinalIgnoreCase) ||
                        col0.Contains('/') || col0.Contains(':') ||
                        col3.Equals("Page", StringComparison.OrdinalIgnoreCase) ||
                        System.Text.RegularExpressions.Regex.IsMatch(col1, @"^\d{1,2}:\d{2}(:\d{2})?$"))
                    {
                        continue;
                    }

                    currentCust = new Customer
                    {
                        CustomerCode = col0.Length > 200 ? col0.Substring(0, 200) : col0,
                        Name = col1.Length > 200 ? col1.Substring(0, 200) : col1,
                        Address = col2.Length > 1000 ? col2.Substring(0, 1000) : col2,
                        TaxId = col3.Length > 50 ? col3.Substring(0, 50) : col3,
                        Branch = col4.Length > 100 ? col4.Substring(0, 100) : col4,
                        DeliveryAddress = col5.Length > 1000 ? col5.Substring(0, 1000) : col5
                    };
                    list.Add(currentCust);
                }
                else if (currentCust != null && string.IsNullOrEmpty(col0) && string.IsNullOrEmpty(col1))
                {
                    if (!string.IsNullOrEmpty(col2))
                        currentCust.Address = (currentCust.Address + " " + col2).Trim();
                    if (!string.IsNullOrEmpty(col5))
                        currentCust.DeliveryAddress = (currentCust.DeliveryAddress + " " + col5).Trim();
                }
            }

            return list;
        }

        public string? FindLocalCustomerMasterFile()
        {
            var candidatePaths = new[]
            {
                @"f:\อาร์ต\บิลขาย การ์ดลูกหนี้และการติดตามการชำระเงิน\ข้อมูลลูกค้า\ชื่อรายละเอียดลูกค้า.csv",
                @"f:\อาร์ต\บิลขาย การ์ดลูกหนี้และการติดตามการชำระเงิน\ข้อมูลลูกค้า\ชื่อรายละเอียดลูกค้า.XLS",
                @"f:\อาร์ต\บิลขาย การ์ดลูกหนี้และการติดตามการชำระเงิน\ข้อมูลลูกค้า\ชื่อรายละเอียดลูกค้า.xlsx",
                @"c:\Users\User2\Desktop\อาร์ต\บิลขาย การ์ดลูกหนี้และการติดตามการชำระเงิน\ข้อมูลลูกค้า\ชื่อรายละเอียดลูกค้า.csv",
                @"c:\Users\User2\Desktop\อาร์ต\บิลขาย การ์ดลูกหนี้และการติดตามการชำระเงิน\ข้อมูลลูกค้า\ชื่อรายละเอียดลูกค้า.XLS",
                @"c:\Users\User2\Desktop\อาร์ต\บิลขาย การ์ดลูกหนี้และการติดตามการชำระเงิน\ข้อมูลลูกค้า\ชื่อรายละเอียดลูกค้า.xlsx",
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "ข้อมูลลูกค้า", "ชื่อรายละเอียดลูกค้า.csv"),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "ข้อมูลลูกค้า", "ชื่อรายละเอียดลูกค้า.XLS"),
                Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "ข้อมูลลูกค้า", "ชื่อรายละเอียดลูกค้า.xlsx")
            };

            foreach (var p in candidatePaths)
            {
                try
                {
                    if (File.Exists(p)) return Path.GetFullPath(p);
                }
                catch { }
            }
            return null;
        }

        public async Task<(int inserted, int updated, int total)> ImportCustomersAsync(Stream stream, string fileName)
        {
            var conf = new ExcelReaderConfiguration { FallbackEncoding = Encoding.GetEncoding(874) };
            using var reader = fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                ? ExcelReaderFactory.CreateCsvReader(stream, conf)
                : ExcelReaderFactory.CreateReader(stream, conf);

            var ds = reader.AsDataSet(new ExcelDataSetConfiguration { ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false } });
            var tbl = ds.Tables[0];
            if (tbl == null || tbl.Rows.Count < 2) return (0, 0, 0);

            var parsedCustomers = CleanAndParseCustomers(tbl);
            var codes = parsedCustomers.Select(c => c.CustomerCode).Distinct().ToList();
            var existingCustomers = await _db.Customers.Where(c => codes.Contains(c.CustomerCode)).ToDictionaryAsync(c => c.CustomerCode);

            int inserted = 0, updated = 0;
            foreach (var c in parsedCustomers.GroupBy(x => x.CustomerCode).Select(g => g.First()))
            {
                if (existingCustomers.TryGetValue(c.CustomerCode, out var ex))
                {
                    if (!string.IsNullOrWhiteSpace(c.Name) && (string.IsNullOrWhiteSpace(ex.Name) || c.Name.Length >= ex.Name.Length))
                        ex.Name = c.Name;
                    if (!string.IsNullOrWhiteSpace(c.Address)) ex.Address = c.Address;
                    if (!string.IsNullOrWhiteSpace(c.TaxId)) ex.TaxId = c.TaxId;
                    if (!string.IsNullOrWhiteSpace(c.Branch)) ex.Branch = c.Branch;
                    if (!string.IsNullOrWhiteSpace(c.DeliveryAddress)) ex.DeliveryAddress = c.DeliveryAddress;
                    if (!string.IsNullOrWhiteSpace(c.District) && string.IsNullOrWhiteSpace(ex.District)) ex.District = c.District;
                    if (!string.IsNullOrWhiteSpace(c.Province) && string.IsNullOrWhiteSpace(ex.Province)) ex.Province = c.Province;
                    if (!string.IsNullOrWhiteSpace(c.Phone) && string.IsNullOrWhiteSpace(ex.Phone)) ex.Phone = c.Phone;
                    updated++;
                }
                else
                {
                    _db.Customers.Add(c);
                    existingCustomers[c.CustomerCode] = c;
                    inserted++;
                }

                if ((inserted + updated) % 200 == 0)
                {
                    await _db.SaveChangesAsync();
                }
            }

            await _db.SaveChangesAsync();

            // Auto-sync CustomerName to SalesBills and OutstandingDebts
            if (codes.Count > 0)
            {
                try
                {
                    await _db.Database.ExecuteSqlRawAsync(@"
                        UPDATE ""SalesBills"" sb
                        SET ""CustomerName"" = CASE WHEN c.""Name"" IS NOT NULL AND c.""Name"" != '' AND LENGTH(c.""Name"") > COALESCE(LENGTH(sb.""CustomerName""), 0) THEN c.""Name"" ELSE sb.""CustomerName"" END,
                            ""District"" = CASE WHEN (sb.""District"" IS NULL OR sb.""District"" = '') AND (c.""District"" IS NOT NULL AND c.""District"" != '') THEN c.""District"" ELSE sb.""District"" END,
                            ""Province"" = CASE WHEN (sb.""Province"" IS NULL OR sb.""Province"" = '') AND (c.""Province"" IS NOT NULL AND c.""Province"" != '') THEN c.""Province"" ELSE sb.""Province"" END,
                            ""Phone"" = CASE WHEN (sb.""Phone"" IS NULL OR sb.""Phone"" = '') AND (c.""Phone"" IS NOT NULL AND c.""Phone"" != '') THEN c.""Phone"" ELSE sb.""Phone"" END,
                            ""Credit"" = CASE WHEN sb.""Credit"" <= 0 AND c.""Credit"" > 0 THEN c.""Credit"" ELSE sb.""Credit"" END
                        FROM ""Customers"" c
                        WHERE sb.""CustomerCode"" = c.""CustomerCode"";

                        UPDATE ""OutstandingDebts"" od
                        SET ""CustomerName"" = CASE WHEN c.""Name"" IS NOT NULL AND c.""Name"" != '' AND LENGTH(c.""Name"") > COALESCE(LENGTH(od.""CustomerName""), 0) THEN c.""Name"" ELSE od.""CustomerName"" END,
                            ""District"" = CASE WHEN (od.""District"" IS NULL OR od.""District"" = '') AND (c.""District"" IS NOT NULL AND c.""District"" != '') THEN c.""District"" ELSE od.""District"" END,
                            ""Province"" = CASE WHEN (od.""Province"" IS NULL OR od.""Province"" = '') AND (c.""Province"" IS NOT NULL AND c.""Province"" != '') THEN c.""Province"" ELSE od.""Province"" END,
                            ""Credit"" = CASE WHEN od.""Credit"" <= 0 AND c.""Credit"" > 0 THEN c.""Credit"" ELSE od.""Credit"" END
                        FROM ""Customers"" c
                        WHERE od.""CustomerCode"" = c.""CustomerCode"";");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning("Customer sync raw sql error: {msg}", ex.Message);
                }
            }

            return (inserted, updated, parsedCustomers.Count);
        }

        public async Task<(bool success, string message, int inserted, int updated, int total)> ImportCustomersFromLocalFileAsync()
        {
            var path = FindLocalCustomerMasterFile();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return (false, "ไม่พบไฟล์ชื่อรายละเอียดลูกค้าในโฟลเดอร์เครื่อง (ตรวจสอบที่ โฟลเดอร์ข้อมูลลูกค้า)", 0, 0, 0);
            }

            using var stream = File.OpenRead(path);
            var (ins, upd, tot) = await ImportCustomersAsync(stream, Path.GetFileName(path));
            return (true, $"ซิงค์ข้อมูลลูกค้าสำเร็จจากไฟล์ '{Path.GetFileName(path)}': เพิ่มลูกค้าใหม่ {ins:N0} ราย, อัปเดตข้อมูล {upd:N0} ราย (รวม {tot:N0} ราย)", ins, upd, tot);
        }

        public Dictionary<string, Customer> TryGetCustomersFromLocalFile(List<string> custCodes)
        {
            var result = new Dictionary<string, Customer>();
            if (custCodes == null || custCodes.Count == 0) return result;

            try
            {
                var path = FindLocalCustomerMasterFile();
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return result;

                using var stream = File.OpenRead(path);
                var conf = new ExcelReaderConfiguration { FallbackEncoding = Encoding.GetEncoding(874) };
                using var reader = path.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                    ? ExcelReaderFactory.CreateCsvReader(stream, conf)
                    : ExcelReaderFactory.CreateReader(stream, conf);

                var ds = reader.AsDataSet(new ExcelDataSetConfiguration { ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false } });
                var tbl = ds.Tables[0];
                if (tbl == null) return result;

                var list = CleanAndParseCustomers(tbl);
                var targetCodes = custCodes.ToHashSet();
                foreach (var c in list)
                {
                    if (targetCodes.Contains(c.CustomerCode) && !result.ContainsKey(c.CustomerCode))
                    {
                        result[c.CustomerCode] = c;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning("TryGetCustomersFromLocalFile error: {msg}", ex.Message);
            }

            return result;
        }

        // ==========================================
        // PREVIEW / CONFIRM SALES BILL FLOW
        // ==========================================
        private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ImportPreviewResult> _previewCache = new();
        public static void SetPreview(string id, ImportPreviewResult preview) => _previewCache[id] = preview;
        public static ImportPreviewResult? GetPreview(string id) => _previewCache.TryGetValue(id, out var p) ? p : null;
        public static void RemovePreview(string id) => _previewCache.TryRemove(id, out _);

        public async Task<ImportPreviewResult> PreviewSalesBillAsync(Stream stream, string sourceMonth, bool isCurrentMonth, string fileName)
        {
            var result = new ImportPreviewResult { FileType = sourceMonth, FileName = fileName, IsCurrentMonth = isCurrentMonth };
            var conf = new ExcelReaderConfiguration { FallbackEncoding = Encoding.GetEncoding(874) };
            using var reader = fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                ? ExcelReaderFactory.CreateCsvReader(stream, conf)
                : ExcelReaderFactory.CreateReader(stream, conf);

            var ds = reader.AsDataSet(new ExcelDataSetConfiguration { ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false } });
            var tbl = ds.Tables[0];
            if (tbl == null || tbl.Rows.Count < 2) return result;

            var parsedBills = CleanAndParseSalesBills(tbl, out DateTime maxDate);
            result.LatestDate = maxDate;
            result.TotalRows = parsedBills.Count;
            result.TotalAmount = parsedBills.Sum(b => b.TotalAmount);

            var billNos = parsedBills.Select(b => b.BillNo).Distinct().ToList();
            var existingBills = await _db.SalesBills.Where(b => billNos.Contains(b.BillNo)).ToDictionaryAsync(b => b.BillNo);

            // Check which customers are new
            var allCustCodes = parsedBills.Where(b => !string.IsNullOrEmpty(b.CustomerCode)).Select(b => b.CustomerCode).Distinct().ToList();
            var existingCustCodes = (await _db.Customers.Where(c => allCustCodes.Contains(c.CustomerCode)).Select(c => c.CustomerCode).ToListAsync()).ToHashSet();

            foreach (var b in parsedBills)
            {
                if (!string.IsNullOrEmpty(b.CustomerCode) && !existingCustCodes.Contains(b.CustomerCode))
                {
                    b.IsNewCustomer = true;
                }

                if (existingBills.TryGetValue(b.BillNo, out var ex))
                {
                    if (Math.Abs(ex.TotalAmount - b.TotalAmount) < 0.01m)
                    {
                        b.StatusType = "SAME";
                        b.ExistingAmount = ex.TotalAmount;
                        result.DuplicateSameCount++;
                    }
                    else
                    {
                        b.StatusType = "CHANGED";
                        b.ExistingAmount = ex.TotalAmount;
                        result.DuplicateChangedCount++;
                        result.DuplicateAmount += b.TotalAmount;
                    }
                }
                else
                {
                    b.StatusType = "NEW";
                    result.NewCount++;
                    result.NewAmount += b.TotalAmount;
                }
            }

            result.NewCustomerCount = parsedBills.Where(b => b.IsNewCustomer).Select(b => b.CustomerCode).Distinct().Count();
            result.Items = parsedBills;
            SetPreview(result.PreviewId, result);
            return result;
        }

        public async Task<(int inserted, int updated, int skipped, DateTime latestDate)> ConfirmImportSalesBillAsync(string previewId, bool updateDuplicates = true, bool skipDuplicates = false)
        {
            var p = GetPreview(previewId);
            if (p == null) return (0, 0, 0, DateTime.MinValue);

            int inserted = 0, updated = 0, skipped = 0;

            // Ensure Customers exist to prevent foreign key errors
            var custCodes = p.Items.Where(b => !string.IsNullOrEmpty(b.CustomerCode)).Select(b => b.CustomerCode).Distinct().ToList();
            var existingCustEntities = await _db.Customers.Where(c => custCodes.Contains(c.CustomerCode)).ToListAsync();
            var existingCustsSet = existingCustEntities.Select(c => c.CustomerCode).ToHashSet();
            // Build best name map (longest name per customer code from current import)
            var bestNameMap = p.Items
                .Where(b => !string.IsNullOrEmpty(b.CustomerCode) && !string.IsNullOrEmpty(b.CustomerName))
                .GroupBy(b => b.CustomerCode)
                .ToDictionary(g => g.Key!, g => g.OrderByDescending(b => b.CustomerName!.Length).First().CustomerName!);

            // Try auto-enriching new customers from local customer master file if present
            var newCustCodes = custCodes.Where(code => !existingCustsSet.Contains(code)).ToList();
            Dictionary<string, Customer>? localEnriched = null;
            if (newCustCodes.Count > 0)
            {
                localEnriched = TryGetCustomersFromLocalFile(newCustCodes);
            }

            foreach (var b in p.Items)
            {
                if (!string.IsNullOrEmpty(b.CustomerCode) && !existingCustsSet.Contains(b.CustomerCode))
                {
                    Customer newCust;
                    if (localEnriched != null && localEnriched.TryGetValue(b.CustomerCode, out var fromFile))
                    {
                        newCust = fromFile;
                        if (string.IsNullOrEmpty(newCust.District) && !string.IsNullOrEmpty(b.District)) newCust.District = b.District;
                        if (string.IsNullOrEmpty(newCust.Province) && !string.IsNullOrEmpty(b.Province)) newCust.Province = b.Province;
                        if (string.IsNullOrEmpty(newCust.Phone) && !string.IsNullOrEmpty(b.Phone)) newCust.Phone = b.Phone;
                    }
                    else
                    {
                        newCust = new Customer
                        {
                            CustomerCode = b.CustomerCode,
                            Name = b.CustomerName ?? "",
                            District = b.District ?? "",
                            Province = b.Province ?? "",
                            Phone = b.Phone ?? ""
                        };
                    }

                    _db.Customers.Add(newCust);
                    existingCustsSet.Add(b.CustomerCode);
                }
            }
            // Update existing customers if import has a longer name (never overwrite address/taxid)
            foreach (var cust in existingCustEntities)
            {
                if (bestNameMap.TryGetValue(cust.CustomerCode, out var newName) && newName.Length > (cust.Name?.Length ?? 0))
                    cust.Name = newName;
            }
            await _db.SaveChangesAsync();

            var billNos = p.Items.Select(b => b.BillNo).Distinct().ToList();
            var existingBills = await _db.SalesBills.Include(b => b.Items).Where(b => billNos.Contains(b.BillNo)).ToDictionaryAsync(b => b.BillNo);

            foreach (var b in p.Items.GroupBy(x => x.BillNo).Select(g => g.First()))
            {
                if (existingBills.TryGetValue(b.BillNo, out var ex))
                {
                    if (skipDuplicates) { skipped++; continue; }
                    if (updateDuplicates)
                    {
                        ex.BillDate = b.BillDate;
                        ex.CustomerCode = b.CustomerCode;
                        if (string.IsNullOrEmpty(ex.CustomerName) || (b.CustomerName != null && b.CustomerName.Length > ex.CustomerName.Length))
                            ex.CustomerName = b.CustomerName;
                        ex.District = b.District;
                        ex.Province = b.Province;
                        ex.SalesRep = b.SalesRep;
                        if (!string.IsNullOrEmpty(b.Phone)) ex.Phone = b.Phone;
                        ex.Credit = b.Credit;
                        ex.TotalAmount = b.TotalAmount;
                        ex.SourceMonth = p.FileType ?? "";
                        ex.PoNumber = b.PoNumber;

                        _db.SalesBillItems.RemoveRange(ex.Items);
                        if (b.Items != null) { foreach (var i in b.Items) i.BillNo = b.BillNo; }
                        ex.Items = b.Items ?? new List<SalesBillItem>();

                        updated++;
                    }
                }
                else
                {
                    if (b.Items != null) { foreach (var i in b.Items) i.BillNo = b.BillNo; }
                    _db.SalesBills.Add(new SalesBill
                    {
                        BillNo = b.BillNo,
                        BillDate = b.BillDate,
                        CustomerCode = b.CustomerCode,
                        CustomerName = b.CustomerName,
                        District = b.District,
                        Province = b.Province,
                        Phone = b.Phone,
                        Credit = b.Credit,
                        SalesRep = b.SalesRep,
                        TotalAmount = b.TotalAmount,
                        SourceMonth = p.FileType ?? "",
                        PoNumber = b.PoNumber,
                        Items = b.Items ?? new List<SalesBillItem>()
                    });
                    inserted++;
                }

                if ((inserted + updated) % 200 == 0) await _db.SaveChangesAsync();
            }

            await _db.SaveChangesAsync();

            // Auto-correct: update CustomerName from Customers.Name where Customers has a longer name
            // This fixes all truncated names from CD export across all views
            if (custCodes.Count > 0)
            {
                await _db.Database.ExecuteSqlRawAsync(@"
                    UPDATE ""SalesBills"" sb
                    SET ""CustomerName"" = c.""Name""
                    FROM ""Customers"" c
                    WHERE sb.""CustomerCode"" = c.""CustomerCode""
                      AND c.""Name"" IS NOT NULL AND c.""Name"" != ''
                      AND LENGTH(c.""Name"") > COALESCE(LENGTH(sb.""CustomerName""), 0)");
            }

            RemovePreview(previewId);
            return (inserted, updated, skipped, p.LatestDate);
        }

        public async Task<(int inserted, int updated, DateTime latestDate, List<BillPreviewItem> previewItems)> ImportSalesBillAsync(Stream stream, string sourceMonth, bool isCurrentMonth = false, string fileName = "DirectUpload")
        {
            var p = await PreviewSalesBillAsync(stream, sourceMonth, isCurrentMonth, fileName);
            var (ins, upd, _, maxDate) = await ConfirmImportSalesBillAsync(p.PreviewId, updateDuplicates: true, skipDuplicates: false);
            return (ins, upd, maxDate, p.Items.Take(10).ToList());
        }

        // ==========================================
        // IMPORT OUTSTANDING DEBTS FLOW (OVERWRITE 100%)
        // ==========================================
        public async Task<(int count, DateTime latestDate, List<OutstandingDebt> previewRows)> ImportOutstandingDebtsAsync(Stream stream, string fileName = "")
        {
            var conf = new ExcelReaderConfiguration { FallbackEncoding = Encoding.GetEncoding(874) };
            using var reader = fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                ? ExcelReaderFactory.CreateCsvReader(stream, conf)
                : ExcelReaderFactory.CreateReader(stream, conf);

            var ds = reader.AsDataSet(new ExcelDataSetConfiguration { ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false } });
            var tbl = ds.Tables[0];
            if (tbl == null || tbl.Rows.Count < 2) return (0, DateTime.MinValue, new List<OutstandingDebt>());

            var cleanedDebts = CleanAndParseDebtors(tbl, out DateTime maxDate);

            // Ensure Customers exist to prevent foreign key errors
            var custCodes = cleanedDebts.Where(d => !string.IsNullOrEmpty(d.CustomerCode)).Select(d => d.CustomerCode).Distinct().ToList();
            var existingCustEntitiesOD = await _db.Customers.Where(c => custCodes.Contains(c.CustomerCode)).ToListAsync();
            var existingCustsOD = existingCustEntitiesOD.Select(c => c.CustomerCode).ToHashSet();
            // Build best name map (longest name per customer code from current import)
            var bestNameMapOD = cleanedDebts
                .Where(d => !string.IsNullOrEmpty(d.CustomerCode) && !string.IsNullOrEmpty(d.CustomerName))
                .GroupBy(d => d.CustomerCode)
                .ToDictionary(g => g.Key!, g => g.OrderByDescending(d => d.CustomerName!.Length).First().CustomerName!);
            foreach (var d in cleanedDebts)
            {
                if (!string.IsNullOrEmpty(d.CustomerCode) && !existingCustsOD.Contains(d.CustomerCode))
                {
                    _db.Customers.Add(new Customer
                    {
                        CustomerCode = d.CustomerCode,
                        Name = d.CustomerName ?? "",
                        District = d.District ?? "",
                        Province = d.Province ?? ""
                    });
                    existingCustsOD.Add(d.CustomerCode);
                }
            }
            // Update existing customers if import has a longer name
            foreach (var cust in existingCustEntitiesOD)
            {
                if (bestNameMapOD.TryGetValue(cust.CustomerCode, out var newNameOD) && newNameOD.Length > (cust.Name?.Length ?? 0))
                    cust.Name = newNameOD;
            }
            await _db.SaveChangesAsync();

            // Clear old outstanding debts (100% overwrite)
            _db.OutstandingDebts.RemoveRange(_db.OutstandingDebts.Where(d => d.Status == DebtStatus.Outstanding));
            await _db.SaveChangesAsync();

            // Insert new cleaned debts
            int count = 0;
            foreach (var d in cleanedDebts)
            {
                _db.OutstandingDebts.Add(d);
                count++;
                if (count % 200 == 0)
                {
                    try { await _db.SaveChangesAsync(); }
                    catch { _db.ChangeTracker.Clear(); }
                }
            }
            await _db.SaveChangesAsync();

            // Auto-correct: update CustomerName from Customers.Name where Customers has a longer name
            if (custCodes.Count > 0)
            {
                await _db.Database.ExecuteSqlRawAsync(@"
                    UPDATE ""OutstandingDebts"" od
                    SET ""CustomerName"" = c.""Name""
                    FROM ""Customers"" c
                    WHERE od.""CustomerCode"" = c.""CustomerCode""
                      AND c.""Name"" IS NOT NULL AND c.""Name"" != ''
                      AND LENGTH(c.""Name"") > COALESCE(LENGTH(od.""CustomerName""), 0)");
            }

            if (_db.Database.IsNpgsql())
            {
                try
                {
                    await _db.Database.ExecuteSqlRawAsync(@"
                        -- 1. บิลที่การ์ดลูกหนี้ระบุเป็นยกเลิก (Status = 14) ให้ปรับบิลขายเป็น IsCancelled = true และ IsFullyPaid = false
                        UPDATE ""SalesBills"" b
                        SET ""IsCancelled"" = true, ""IsFullyPaid"" = false
                        WHERE EXISTS (
                            SELECT 1 FROM ""OutstandingDebts"" d
                            WHERE d.""BillNo"" = b.""BillNo""
                            AND d.""Status"" = 14
                        );

                        -- 2. บิลที่ถูกยกเลิก ต้องไม่เป็น IsFullyPaid
                        UPDATE ""SalesBills""
                        SET ""IsFullyPaid"" = false
                        WHERE ""IsCancelled"" = true AND ""IsFullyPaid"" = true;

                        -- 3. บิลเก่าปี 2568 และก่อนหน้า (< 2026-01-01): 
                        -- ยึดยอดยกมาในอดีต ถ้าไม่มียอดค้างใน OutstandingDebts และไม่ยกเลิก ให้ถือว่ารับชำระแล้ว
                        UPDATE ""SalesBills"" b
                        SET ""IsFullyPaid"" = true
                        WHERE ""IsFullyPaid"" = false
                        AND ""IsCancelled"" = false
                        AND b.""BillDate"" < '2026-01-01'
                        AND NOT EXISTS (
                            SELECT 1 FROM ""OutstandingDebts"" d
                            WHERE d.""BillNo"" = b.""BillNo""
                            AND d.""Status"" NOT IN (1, 2, 3, 14)
                            AND (d.""RemainingAmount"" > 0 OR d.""Status"" = 4 OR d.""Status"" = 100)
                            AND d.""FullyPaidDate"" IS NULL
                        );

                        -- 4. บิลปัจจุบันปี 2569 เป็นต้นไป (>= 2026-01-01):
                        -- ต้องมีเลขที่ใบเสร็จรับเงิน หรือมีการ์ดลูกหนี้ที่มีสถานะชำระแล้ว (1, 2, 3) เท่านั้น จึงจะถือว่า IsFullyPaid = true
                        UPDATE ""SalesBills"" b
                        SET ""IsFullyPaid"" = true
                        WHERE ""IsFullyPaid"" = false
                        AND ""IsCancelled"" = false
                        AND b.""BillDate"" >= '2026-01-01'
                        AND (
                            (b.""ReceiptNo"" IS NOT NULL AND b.""ReceiptNo"" != '')
                            OR EXISTS (
                                SELECT 1 FROM ""OutstandingDebts"" d
                                WHERE d.""BillNo"" = b.""BillNo""
                                AND (d.""Status"" IN (1, 2, 3) OR (d.""RemainingAmount"" <= 0 AND d.""FullyPaidDate"" IS NOT NULL))
                            )
                        );

                        -- 5. หากมีลูกหนี้คงเหลือที่ยังค้างอยู่ ต้องปลด IsFullyPaid = false เสมอ
                        UPDATE ""SalesBills"" b
                        SET ""IsFullyPaid"" = false
                        WHERE ""IsFullyPaid"" = true
                        AND EXISTS (
                            SELECT 1 FROM ""OutstandingDebts"" d
                            WHERE d.""BillNo"" = b.""BillNo""
                            AND d.""Status"" NOT IN (1, 2, 3, 14)
                            AND (d.""RemainingAmount"" > 0 OR d.""Status"" = 4 OR d.""Status"" = 100)
                            AND d.""FullyPaidDate"" IS NULL
                        );");
                }
                catch { }
            }

            return (count, maxDate, cleanedDebts.Take(10).ToList());
        }

        // ==========================================
        // PREVIEW / CONFIRM RECEIPT MATCH FLOW
        // ==========================================
        private static readonly Dictionary<string, ReceiptPreviewResult> _receiptPreviews = new();

        public async Task<ReceiptPreviewResult> PreviewReceiptMatchAsync(Stream stream, string fileName = "")
        {
            var conf = new ExcelReaderConfiguration { FallbackEncoding = Encoding.GetEncoding(874) };
            using var reader = fileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)
                ? ExcelReaderFactory.CreateCsvReader(stream, conf)
                : ExcelReaderFactory.CreateReader(stream, conf);

            var ds = reader.AsDataSet(new ExcelDataSetConfiguration { ConfigureDataTable = _ => new ExcelDataTableConfiguration { UseHeaderRow = false } });
            var tbl = ds.Tables[0];

            var result = new ReceiptPreviewResult { FileName = fileName };
            if (tbl == null || tbl.Rows.Count < 2)
            {
                result.PreviewId = Guid.NewGuid().ToString("N");
                lock (_receiptPreviews) { _receiptPreviews[result.PreviewId] = result; }
                return result;
            }

            var cleanedRows = CleanAndParseReceipts(tbl, out DateTime maxDate);
            result.LatestDate = maxDate;
            result.TotalRows = cleanedRows.Count;
            result.TotalAmount = cleanedRows.Sum(r => r.Amount);

            var billNosInFile = cleanedRows.Select(r => r.BillNo).Distinct().ToList();

            // Query existing bills in SalesBills
            var existingSalesBills = await _db.SalesBills
                .Where(b => billNosInFile.Contains(b.BillNo))
                .ToListAsync();
            var salesBillsDict = existingSalesBills
                .GroupBy(b => b.BillNo)
                .ToDictionary(g => g.Key, g => g.First());

            // Query existing debts in OutstandingDebts
            var existingDebts = await _db.OutstandingDebts
                .Where(d => billNosInFile.Contains(d.BillNo))
                .ToListAsync();
            var debtsDict = existingDebts
                .GroupBy(d => d.BillNo)
                .ToDictionary(g => g.Key, g => g.First());

            // Customers lookup
            var custCodes = cleanedRows.Where(r => !string.IsNullOrEmpty(r.CustomerCode)).Select(r => r.CustomerCode).Distinct().ToList();
            var custMap = await _db.Customers
                .Where(c => custCodes.Contains(c.CustomerCode))
                .ToDictionaryAsync(c => c.CustomerCode, c => c.Name);

            foreach (var pr in cleanedRows)
            {
                bool foundInBills = salesBillsDict.TryGetValue(pr.BillNo, out var sb);
                bool foundInDebts = debtsDict.TryGetValue(pr.BillNo, out var db);

                pr.FoundInSalesBills = foundInBills;
                pr.FoundInDebts = foundInDebts;

                // Customer Name
                if (!string.IsNullOrEmpty(pr.CustomerCode) && custMap.TryGetValue(pr.CustomerCode, out var cname))
                {
                    pr.CustomerName = cname;
                }
                else if (sb != null && !string.IsNullOrEmpty(sb.CustomerName))
                {
                    pr.CustomerName = sb.CustomerName;
                }
                else if (db != null && !string.IsNullOrEmpty(db.CustomerName))
                {
                    pr.CustomerName = db.CustomerName;
                }

                // Determine Bill Amount from DB
                decimal billAmt = 0;
                if (sb != null && sb.TotalAmount > 0) billAmt = sb.TotalAmount;
                else if (db != null) billAmt = db.OriginalAmount > 0 ? db.OriginalAmount : db.RemainingAmount;
                pr.BillAmount = billAmt;
                pr.AmountDiff = pr.Amount - billAmt;

                // Existing Receipt in DB
                string existingReceipt = "";
                if (sb != null && !string.IsNullOrEmpty(sb.ReceiptNo)) existingReceipt = sb.ReceiptNo;
                else if (db != null && !string.IsNullOrEmpty(db.ReceiptNo)) existingReceipt = db.ReceiptNo;
                pr.ExistingReceiptNo = existingReceipt;

                if (!foundInBills && !foundInDebts)
                {
                    // Case 1: NOT FOUND in system (missing bill)
                    pr.Status = "NOT_FOUND";
                    result.NotFoundCount++;
                    result.NotFoundAmount += pr.Amount;
                    result.NotFoundRows.Add(pr);
                }
                else if (!string.IsNullOrEmpty(existingReceipt))
                {
                    if (string.Equals(existingReceipt.Trim(), pr.ReceiptNo.Trim(), StringComparison.OrdinalIgnoreCase))
                    {
                        // Case 2: ALREADY MATCHED (same receipt number already recorded)
                        pr.Status = "ALREADY_MATCHED";
                        result.AlreadyMatchedCount++;
                        result.AlreadyMatchedAmount += pr.Amount;
                        result.AlreadyMatchedRows.Add(pr);
                    }
                    else
                    {
                        // Case 3: RECEIPT CHANGED (different receipt number recorded previously)
                        pr.Status = "RECEIPT_CHANGED";
                        pr.IsDuplicate = true;
                        result.ReceiptChangedCount++;
                        result.ReceiptChangedAmount += pr.Amount;
                        result.Duplicates.Add(pr);
                    }
                }
                else
                {
                    // Case 4: NEW MATCH
                    pr.Status = "NEW_MATCH";
                    result.NewMatchCount++;
                    result.NewMatchAmount += pr.Amount;
                    result.NewRows.Add(pr);
                }

                if (billAmt > 0 && Math.Abs(pr.Amount - billAmt) > 0.01m)
                {
                    result.AmountMismatchCount++;
                }

                result.AllRows.Add(pr);
            }

            result.PreviewId = Guid.NewGuid().ToString("N");
            lock (_receiptPreviews) { _receiptPreviews[result.PreviewId] = result; }
            return result;
        }

        public static ReceiptPreviewResult? GetReceiptPreview(string previewId)
        {
            lock (_receiptPreviews) { return _receiptPreviews.TryGetValue(previewId, out var r) ? r : null; }
        }

        public static void RemoveReceiptPreview(string previewId)
        {
            lock (_receiptPreviews) { _receiptPreviews.Remove(previewId); }
        }

        public async Task<(int matched, int notFound, DateTime latestDate)> ConfirmReceiptMatchAsync(
            string previewId, bool updateDuplicates, List<string>? selectedDuplicateBillNos = null)
        {
            ReceiptPreviewResult? preview;
            lock (_receiptPreviews) { _receiptPreviews.TryGetValue(previewId, out preview); }

            var rowsToProcess = new List<ReceiptPreviewRow>();
            DateTime latestDate = preview?.LatestDate ?? DateTime.MinValue;

            if (preview != null)
            {
                // Process all new matches
                rowsToProcess.AddRange(preview.NewRows);

                // Process changed receipts if selected or if updateDuplicates is true
                if (updateDuplicates)
                {
                    var dups = selectedDuplicateBillNos != null && selectedDuplicateBillNos.Count > 0
                        ? preview.Duplicates.Where(d => selectedDuplicateBillNos.Contains(d.BillNo)).ToList()
                        : preview.Duplicates;
                    rowsToProcess.AddRange(dups);
                }

                // Also ensure already matched rows have fully paid flag verified
                rowsToProcess.AddRange(preview.AlreadyMatchedRows);
            }

            int matched = 0, notFound = 0;

            foreach (var pr in rowsToProcess)
            {
                bool isMatch = false;

                var existingBills = await _db.SalesBills.Where(b => b.BillNo == pr.BillNo).ToListAsync();
                if (!string.IsNullOrEmpty(pr.CustomerCode))
                    existingBills = existingBills.Where(b => b.CustomerCode == pr.CustomerCode).ToList();

                if (existingBills.Any())
                {
                    foreach (var b in existingBills)
                    {
                        b.ReceiptNo = pr.ReceiptNo;
                        if (pr.ReceiptDate != DateTime.MinValue) b.ReceiptDate = pr.ReceiptDate;
                        b.IsFullyPaid = true;
                    }
                    isMatch = true;
                }

                var existingDebts = await _db.OutstandingDebts.Where(d => d.BillNo == pr.BillNo).ToListAsync();
                if (!string.IsNullOrEmpty(pr.CustomerCode))
                    existingDebts = existingDebts.Where(d => d.CustomerCode == pr.CustomerCode).ToList();

                if (existingDebts.Any())
                {
                    foreach (var d in existingDebts)
                    {
                        d.ReceiptNo = pr.ReceiptNo;
                        if (pr.ReceiptDate != DateTime.MinValue) d.ReceiptDate = pr.ReceiptDate;
                        d.RemainingAmount = 0;
                        d.Status = DebtStatus.PaidTransfer;
                        d.FullyPaidDate = d.ReceiptDate ?? DateTime.Now;
                        d.PaidDate = d.ReceiptDate ?? DateTime.Now;
                    }
                    isMatch = true;
                }

                if (isMatch) matched++; else notFound++;
                if ((matched + notFound) % 200 == 0) await _db.SaveChangesAsync();
            }

            await _db.SaveChangesAsync();
            if (preview != null) RemoveReceiptPreview(previewId);
            return (matched, notFound, latestDate);
        }

        // ==========================================
        // DATE & NUMBER PARSING UTILITIES
        // ==========================================
        public static DateTime ParseThaiDate(object? obj)
        {
            if (obj == null) return DateTime.MinValue;

            if (obj is DateTime dt)
            {
                int y = dt.Year;
                int m = dt.Month;
                int d = dt.Day;
                if (y > 2500) y -= 543;
                else if (y < 100) y += 2000;
                if (y > 2050 && y <= 2100) y -= 43;
                try { return new DateTime(y, m, d); } catch { return dt; }
            }

            if (obj is double dVal && dVal > 30000 && dVal < 60000)
            {
                try
                {
                    var dtOa = DateTime.FromOADate(dVal);
                    int y = dtOa.Year;
                    int m = dtOa.Month;
                    int d = dtOa.Day;
                    if (y > 2500) y -= 543;
                    else if (y < 100) y += 2000;
                    if (y > 2050 && y <= 2100) y -= 43;
                    return new DateTime(y, m, d);
                }
                catch { }
            }

            string s = obj.ToString() ?? "";
            if (string.IsNullOrWhiteSpace(s)) return DateTime.MinValue;
            s = s.Replace("\u00a0", " ").Trim();

            if (s.Contains("/"))
            {
                var parts = s.Split('/');
                if (parts.Length >= 3)
                {
                    string p0 = parts[0].Trim();
                    string p1 = parts[1].Trim();
                    string p2 = parts[2].Split(' ')[0].Trim();

                    if (int.TryParse(p0, out int d) && int.TryParse(p1, out int m) && int.TryParse(p2, out int y))
                    {
                        if (y > 2500) y -= 543;
                        else if (y < 100) y += 2000;
                        if (y > 2050 && y <= 2100) y -= 43;
                        try { return new DateTime(y, m, d); } catch { }
                    }
                }
            }

            if (s.Contains("-"))
            {
                var parts = s.Split('-');
                if (parts.Length >= 3)
                {
                    string p0 = parts[0].Trim();
                    string p1 = parts[1].Trim();
                    string p2 = parts[2].Split(' ')[0].Trim();

                    if (p0.Length == 4 && int.TryParse(p0, out int y) && int.TryParse(p1, out int m) && int.TryParse(p2, out int d))
                    {
                        if (y > 2500) y -= 543;
                        else if (y > 2050 && y <= 2100) y -= 43;
                        try { return new DateTime(y, m, d); } catch { }
                    }
                    else if (int.TryParse(p0, out int d2) && int.TryParse(p1, out int m2) && int.TryParse(p2, out int y2))
                    {
                        if (y2 > 2500) y2 -= 543;
                        else if (y2 < 100) y2 += 2000;
                        if (y2 > 2050 && y2 <= 2100) y2 -= 43;
                        try { return new DateTime(y2, m2, d2); } catch { }
                    }
                }
            }

            if (DateTime.TryParseExact(s, new[] { "d/M/yyyy", "dd/MM/yyyy", "d/M/yyyy H:mm:ss", "dd/MM/yyyy HH:mm:ss" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtExact))
            {
                if (dtExact.Year > 2500) dtExact = dtExact.AddYears(-543);
                return dtExact;
            }

            return DateTime.MinValue;
        }

        public static decimal ParseDecimal(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            s = s.Replace(",", "").Trim();
            return decimal.TryParse(s, out decimal result) ? result : 0;
        }

        public static int ParseInt(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return 0;
            var match = Regex.Match(s, @"\d+");
            return match.Success ? int.Parse(match.Value) : 0;
        }
    }

    public class ReceiptPreviewRow
    {
        public string ReceiptNo { get; set; } = "";
        public string NewReceiptNo { get => ReceiptNo; set => ReceiptNo = value; }
        public string BillNo { get; set; } = "";
        public DateTime ReceiptDate { get; set; }
        public string ReceiptDateStr { get; set; } = "";
        public string CustomerCode { get; set; } = "";
        public string CustomerName { get; set; } = "";
        public decimal Amount { get; set; }
        public decimal BillAmount { get; set; }
        public decimal AmountDiff { get; set; }
        public string ExistingReceiptNo { get; set; } = "";
        public bool IsDuplicate { get; set; }
        public string Status { get; set; } = "NEW_MATCH"; // NEW_MATCH, ALREADY_MATCHED, RECEIPT_CHANGED, NOT_FOUND
        public bool FoundInSalesBills { get; set; }
        public bool FoundInDebts { get; set; }
    }

    public class ReceiptPreviewResult
    {
        public string PreviewId { get; set; } = "";
        public string FileName { get; set; } = "";
        public DateTime LatestDate { get; set; }
        public int TotalRows { get; set; }
        public decimal TotalAmount { get; set; }

        public int NewMatchCount { get; set; }
        public decimal NewMatchAmount { get; set; }

        public int AlreadyMatchedCount { get; set; }
        public decimal AlreadyMatchedAmount { get; set; }

        public int ReceiptChangedCount { get; set; }
        public decimal ReceiptChangedAmount { get; set; }

        public int NotFoundCount { get; set; }
        public decimal NotFoundAmount { get; set; }

        public int AmountMismatchCount { get; set; }

        public List<ReceiptPreviewRow> NewRows { get; set; } = new();
        public List<ReceiptPreviewRow> Duplicates { get; set; } = new();
        public List<ReceiptPreviewRow> AlreadyMatchedRows { get; set; } = new();
        public List<ReceiptPreviewRow> NotFoundRows { get; set; } = new();
        public List<ReceiptPreviewRow> AllRows { get; set; } = new();
    }
}
