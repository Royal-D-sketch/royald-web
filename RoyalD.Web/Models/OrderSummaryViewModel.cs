namespace RoyalD.Web.Models
{
    public class OrderSummaryBillGroup
    {
        public string BillNo { get; set; } = string.Empty;
        public DateTime BillDate { get; set; }
        public string PoNumber { get; set; } = string.Empty;
        public string CustomerCode { get; set; } = string.Empty;
        public string CustomerName { get; set; } = string.Empty;
        public string SalesRep { get; set; } = string.Empty;
        public decimal TotalAmount { get; set; }
        public List<SalesBillItem> Items { get; set; } = new();
    }

    public class OrderSummaryViewModel
    {
        public string? Search { get; set; }
        public string? PoSearch { get; set; }
        public string? ProductSearch { get; set; }
        public string? SalesRep { get; set; }
        public string? Region { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int Page { get; set; } = 1;
        public int PageSize { get; set; } = 30;
        public int TotalBills { get; set; }
        public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalBills / PageSize) : 1;
        public decimal GrandTotalAmount { get; set; }
        public List<string> AvailableSalesReps { get; set; } = new();
        public List<OrderSummaryBillGroup> Bills { get; set; } = new();
    }
}
