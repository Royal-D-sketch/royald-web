using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using ExcelDataReader;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using RoyalD.Web.Models;
using RoyalD.Web.Services;

class Program
{
    static async Task Main()
    {
        Console.OutputEncoding = Encoding.UTF8;
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

        string dataDir = @"F:\อาร์ต\ข้อมูลฟอร์มใหม่ 29.8.69\7.12.69";
        string custFile = Path.Combine(dataDir, "ข้อมูลลูกค้า ณ. 7.12.69.XLS");
        string billFile = Path.Combine(dataDir, "บิลขาย 1.11.69-7.12.69.csv");
        string debtFile = Path.Combine(dataDir, "ลูกหนี้ ณ. 7.12.69.XLS");
        string receiptFile = Path.Combine(dataDir, "รับเงิน 1.11.69-7.12.69.XLS");

        Console.WriteLine("===============================================================");
        Console.WriteLine("ROYAL-D COMPREHENSIVE BATCH DATA UPDATE - 7.12.69");
        Console.WriteLine($"Folder:  {dataDir}");
        Console.WriteLine($"Cust:    {Path.GetFileName(custFile)} (Exists: {File.Exists(custFile)})");
        Console.WriteLine($"Bills:   {Path.GetFileName(billFile)} (Exists: {File.Exists(billFile)})");
        Console.WriteLine($"Debts:   {Path.GetFileName(debtFile)} (Exists: {File.Exists(debtFile)})");
        Console.WriteLine($"Receipt: {Path.GetFileName(receiptFile)} (Exists: {File.Exists(receiptFile)})");
        Console.WriteLine("===============================================================\n");

        string[] targets = new[]
        {
            "SUPA1|Host=aws-0-ap-southeast-1.pooler.supabase.com;Port=5432;Database=postgres;Username=postgres.pssccxujypweaahkbvdw;Password=029030445Rd*;Pooling=true;Maximum Pool Size=100;SSL Mode=Require;Trust Server Certificate=true;",
            "NEON|Host=ep-fragrant-base-a1tj1zin-pooler.ap-southeast-1.aws.neon.tech;Port=5432;Database=neondb;Username=neondb_owner;Password=npg_2Ngwo5ldhLie;Pooling=true;Maximum Pool Size=100;SSL Mode=Require;Trust Server Certificate=true;"
        };

        foreach (var target in targets)
        {
            var parts = target.Split('|', 2);
            string dbName = parts[0];
            string connStr = parts[1];

            Console.WriteLine($"\n>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>");
            Console.WriteLine($"STARTING PROCESSING FOR DATABASE: {dbName}");
            Console.WriteLine($">>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>>");

            var opt = new DbContextOptionsBuilder<AppDbContext>();
            opt.UseNpgsql(connStr, npg =>
            {
                npg.EnableRetryOnFailure(5, TimeSpan.FromSeconds(10), null);
                npg.CommandTimeout(300);
            });

            using var db = new AppDbContext(opt.Options);
            var importer = new ExcelImportService(db, NullLogger<ExcelImportService>.Instance);

            // ==========================================
            // 1. UPDATE CUSTOMERS (IF FILE PRESENT)
            // ==========================================
            if (File.Exists(custFile))
            {
                Console.WriteLine($"\n[1/4] Importing Customers from '{Path.GetFileName(custFile)}'...");
                using (var fs = File.OpenRead(custFile))
                {
                    var (ins, upd, tot) = await importer.ImportCustomersAsync(fs, Path.GetFileName(custFile));
                    Console.WriteLine($"      -> Customers Result: Inserted={ins:N0}, Updated={upd:N0}, Total Processed={tot:N0}");
                }
            }
            else
            {
                Console.WriteLine($"\n[1/4] Customer file not found or not required, skipping explicit customer import.");
            }

            // ==========================================
            // 2. UPDATE SALES BILLS (1 Nov - 7 Dec)
            // ==========================================
            Console.WriteLine($"\n[2/4] Importing Sales Bills from '{Path.GetFileName(billFile)}'...");
            HashSet<string> csvBillNos;
            using (var fs = File.OpenRead(billFile))
            {
                var preview = await importer.PreviewSalesBillAsync(fs, "บิลขาย 1.11.69-7.12.69", isCurrentMonth: true, fileName: Path.GetFileName(billFile));
                Console.WriteLine($"      -> Preview: TotalRows={preview.TotalRows:N0}, TotalAmount={preview.TotalAmount:N2}, New={preview.NewCount:N0}, Changed={preview.DuplicateChangedCount:N0}, Same={preview.DuplicateSameCount:N0}, MaxDate={preview.LatestDate:dd/MM/yyyy}");

                var (ins, upd, skip, maxDate) = await importer.ConfirmImportSalesBillAsync(preview.PreviewId, updateDuplicates: true);
                Console.WriteLine($"      -> Sales Bills Result: Inserted={ins:N0}, Updated={upd:N0}, Skipped={skip:N0}, LatestDate={maxDate:dd/MM/yyyy}");
                csvBillNos = preview.Items.Select(b => b.BillNo).ToHashSet(StringComparer.OrdinalIgnoreCase);
            }

            // Sync cancellations for bills (1 Nov - 7 Dec) not present in the CD export
            var novStart = new DateTime(2026, 11, 1);
            var novEnd = new DateTime(2026, 12, 7, 23, 59, 59);
            var dbNovBills = await db.SalesBills.Where(b => b.BillDate >= novStart && b.BillDate <= novEnd).ToListAsync();
            int newlyCancelled = 0;
            int newlyReactivated = 0;
            foreach (var b in dbNovBills)
            {
                if (!csvBillNos.Contains(b.BillNo) && !b.IsCancelled)
                {
                    b.IsCancelled = true;
                    b.CancelledBy = "ART";
                    b.CancelledDate = DateTime.UtcNow;
                    b.CancelledReason = "ยกเลิกในระบบ CD (ไม่มีในรายงานบิลขาย 1.11.69-7.12.69)";
                    newlyCancelled++;
                    Console.WriteLine($"      -> Marked Cancelled: {b.BillNo} ({b.BillDate:dd/MM/yyyy}) Amt={b.TotalAmount:N2} Cust={b.CustomerName}");
                }
                else if (csvBillNos.Contains(b.BillNo) && b.IsCancelled)
                {
                    b.IsCancelled = false;
                    b.CancelledBy = null;
                    b.CancelledDate = null;
                    b.CancelledReason = null;
                    newlyReactivated++;
                    Console.WriteLine($"      -> Reactivated Active Bill: {b.BillNo} ({b.BillDate:dd/MM/yyyy}) Amt={b.TotalAmount:N2} Cust={b.CustomerName}");
                }
            }
            if (newlyCancelled > 0 || newlyReactivated > 0)
            {
                await db.SaveChangesAsync();
                Console.WriteLine($"      -> Saved {newlyCancelled} cancelled and {newlyReactivated} reactivated November bills.");
            }

            // ==========================================
            // 3. UPDATE OUTSTANDING DEBTS (100% OVERWRITE)
            // ==========================================
            Console.WriteLine($"\n[3/4] Importing Outstanding Debts (100% overwrite) from '{Path.GetFileName(debtFile)}'...");
            using (var fs = File.OpenRead(debtFile))
            {
                var (count, latestDate, previewRows) = await importer.ImportOutstandingDebtsAsync(fs, Path.GetFileName(debtFile));
                Console.WriteLine($"      -> Outstanding Debts Result: Count={count:N0}, LatestDate={latestDate:dd/MM/yyyy}");
            }

            // ==========================================
            // 4. UPDATE RECEIPTS / MATCHING (1-19 Nov)
            // ==========================================
            Console.WriteLine($"\n[4/4] Matching Receipts from '{Path.GetFileName(receiptFile)}'...");
            using (var fs = File.OpenRead(receiptFile))
            {
                var preview = await importer.PreviewReceiptMatchAsync(fs, Path.GetFileName(receiptFile));
                Console.WriteLine($"      -> Preview: TotalRows={preview.TotalRows:N0}, TotalAmount={preview.TotalAmount:N2}, NewMatch={preview.NewMatchCount:N0}, Changed={preview.ReceiptChangedCount:N0}, AlreadyMatched={preview.AlreadyMatchedCount:N0}, NotFound={preview.NotFoundCount:N0}, MaxDate={preview.LatestDate:dd/MM/yyyy}");

                var (matched, notFound, maxDate) = await importer.ConfirmReceiptMatchAsync(preview.PreviewId, updateDuplicates: true);
                Console.WriteLine($"      -> Receipts Result: Matched={matched:N0}, NotFound={notFound:N0}, LatestReceiptDate={maxDate:dd/MM/yyyy}");
            }

            // ==========================================
            // 5. AUDIT LOG & REFRESH SIGNAL
            // ==========================================
            db.AuditLogs.Add(new AuditLog
            {
                Username = "ART",
                Action = "BATCH_UPDATE_7.12.69",
                Detail = $"Updated Customers from ข้อมูลลูกค้า ณ. 7.12.69.XLS, SalesBills from บิลขาย 1.11.69-7.12.69.csv (Total: {csvBillNos.Count} bills), OutstandingDebts from ลูกหนี้ ณ. 7.12.69.XLS, Receipts from รับเงิน 1.11.69-7.12.69.XLS.",
                IPAddress = "127.0.0.1",
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
            ReportPrewarmBackgroundService.SignalRefresh();

            // ==========================================
            // 6. DETAILED VERIFICATION
            // ==========================================
            Console.WriteLine($"\n--- VERIFICATION AUDIT FOR {dbName} ---");
            var custCount = await db.Customers.CountAsync();
            var totalSalesBills = await db.SalesBills.CountAsync();
            var novActiveBills = await db.SalesBills.AsNoTracking().Where(b => b.BillDate >= novStart && b.BillDate <= novEnd && !b.IsCancelled).ToListAsync();
            var novCancelledBills = await db.SalesBills.AsNoTracking().Where(b => b.BillDate >= novStart && b.BillDate <= novEnd && b.IsCancelled).ToListAsync();
            var outstandingList = await db.OutstandingDebts.AsNoTracking().Where(d => d.Status == DebtStatus.Outstanding).ToListAsync();
            var novReceiptsList = await db.SalesBills.AsNoTracking().Where(b => !string.IsNullOrEmpty(b.ReceiptNo) && b.ReceiptDate >= novStart && b.ReceiptDate <= novEnd).ToListAsync();

            Console.WriteLine($"Customers in DB:                 {custCount:N0}");
            Console.WriteLine($"Total Sales Bills in DB:         {totalSalesBills:N0}");
            Console.WriteLine($"November Active Bills:           Count = {novActiveBills.Count:N0} | Total Amount = {novActiveBills.Sum(b => b.TotalAmount):N2}");
            Console.WriteLine($"November Cancelled Bills:        Count = {novCancelledBills.Count:N0} | Total Amount = {novCancelledBills.Sum(b => b.TotalAmount):N2}");
            Console.WriteLine($"Current Outstanding Debts:       Count = {outstandingList.Count:N0} | Total Amount = {outstandingList.Sum(d => d.RemainingAmount):N2}");
            Console.WriteLine($"November Paid Bills via Receipt: Count = {novReceiptsList.Count:N0} | Total Amount = {novReceiptsList.Sum(b => b.TotalAmount):N2}");
            Console.WriteLine($"<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<\n");
        }

        Console.WriteLine("===============================================================");
        Console.WriteLine("ALL UPDATES COMPLETED SUCCESSFULLY ACROSS ALL DATABASES!");
        Console.WriteLine("===============================================================");
    }
}
