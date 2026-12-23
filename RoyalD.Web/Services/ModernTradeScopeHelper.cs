using RoyalD.Web.Models;

namespace RoyalD.Web.Services
{
    public static class ModernTradeScopeHelper
    {
        public static IQueryable<SalesBill> ApplySalesBillScope(
            IQueryable<SalesBill> q,
            string? username,
            List<string>? filterReps)
        {
            var u = (username ?? "").Trim();
            if (u.Equals("MT3", StringComparison.OrdinalIgnoreCase))
            {
                return q.Where(b =>
                    (filterReps != null && filterReps.Count > 0 && filterReps.Contains(b.SalesRep))
                    || b.CustomerName.Contains("ปตท. บริหารธุรกิจค้าปลีก"));
            }

            if (u.Equals("MT4", StringComparison.OrdinalIgnoreCase))
            {
                if (filterReps != null && filterReps.Count > 0)
                    q = q.Where(b => filterReps.Contains(b.SalesRep));

                return q.Where(b =>
                    !b.CustomerName.Contains("ฟู้ดแลนด์")
                    && !b.CustomerName.ToLower().Contains("foodland")
                    && !b.CustomerName.Contains("ฟาร์มาฮอฟ"));
            }

            if (u.Equals("MT5", StringComparison.OrdinalIgnoreCase))
            {
                return q.Where(b =>
                    (filterReps != null && filterReps.Count > 0 && filterReps.Contains(b.SalesRep))
                    || b.CustomerName.Contains("ฟู้ดแลนด์")
                    || b.CustomerName.ToLower().Contains("foodland")
                    || b.CustomerName.Contains("บิ๊กซี")
                    || b.CustomerName.ToLower().Contains("bigc")
                    || b.CustomerName.Contains("เซ็นทรัล ฟู้ด โฮลเซลล์")
                    || b.CustomerName.ToLower().Contains("go wholesale")
                    || b.CustomerName.Contains("สุวรรณชาด")
                    || b.CustomerName.Contains("ฟาร์มาฮอฟ")
                    || b.CustomerName.Contains("ซูรูฮะ")
                    || b.CustomerName.Contains("ซุรูฮะ"));
            }

            if (filterReps != null && filterReps.Count > 0)
            {
                q = q.Where(b => filterReps.Contains(b.SalesRep));
            }

            return q;
        }

        public static IQueryable<SalesBillItem> ApplySalesBillItemScope(
            IQueryable<SalesBillItem> q,
            string? username,
            List<string>? filterReps)
        {
            var u = (username ?? "").Trim();
            if (u.Equals("MT3", StringComparison.OrdinalIgnoreCase))
            {
                return q.Where(i =>
                    i.SalesBill != null && (
                        (filterReps != null && filterReps.Count > 0 && filterReps.Contains(i.SalesBill.SalesRep))
                        || i.SalesBill.CustomerName.Contains("ปตท. บริหารธุรกิจค้าปลีก")
                    ));
            }

            if (u.Equals("MT4", StringComparison.OrdinalIgnoreCase))
            {
                if (filterReps != null && filterReps.Count > 0)
                    q = q.Where(i => i.SalesBill != null && filterReps.Contains(i.SalesBill.SalesRep));

                return q.Where(i =>
                    i.SalesBill != null
                    && !i.SalesBill.CustomerName.Contains("ฟู้ดแลนด์")
                    && !i.SalesBill.CustomerName.ToLower().Contains("foodland")
                    && !i.SalesBill.CustomerName.Contains("ฟาร์มาฮอฟ"));
            }

            if (u.Equals("MT5", StringComparison.OrdinalIgnoreCase))
            {
                return q.Where(i =>
                    i.SalesBill != null && (
                        (filterReps != null && filterReps.Count > 0 && filterReps.Contains(i.SalesBill.SalesRep))
                        || i.SalesBill.CustomerName.Contains("ฟู้ดแลนด์")
                        || i.SalesBill.CustomerName.ToLower().Contains("foodland")
                        || i.SalesBill.CustomerName.Contains("บิ๊กซี")
                        || i.SalesBill.CustomerName.ToLower().Contains("bigc")
                        || i.SalesBill.CustomerName.Contains("เซ็นทรัล ฟู้ด โฮลเซลล์")
                        || i.SalesBill.CustomerName.ToLower().Contains("go wholesale")
                        || i.SalesBill.CustomerName.Contains("สุวรรณชาด")
                        || i.SalesBill.CustomerName.Contains("ฟาร์มาฮอฟ")
                        || i.SalesBill.CustomerName.Contains("ซูรูฮะ")
                        || i.SalesBill.CustomerName.Contains("ซุรูฮะ")
                    ));
            }

            if (filterReps != null && filterReps.Count > 0)
            {
                q = q.Where(i => i.SalesBill != null && filterReps.Contains(i.SalesBill.SalesRep));
            }

            return q;
        }
    }
}
