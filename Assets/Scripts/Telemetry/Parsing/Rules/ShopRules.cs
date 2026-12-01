namespace SCTelemetry.Telemetry.Parsing.Rules
{
    /// <summary>
    /// Compra de objeto en tienda. Dos variantes de categoría con el mismo cuerpo:
    /// Sending SShopBuyRequest - playerId[..] shopId[..] shopName[..] kioskId[..] client_price[5587.000000]
    /// itemClassGUID[..] itemName[..] quantity[1] (currencyType[UEC])
    /// </summary>
    public sealed class ShopPurchaseRule : LogRule
    {
        private readonly string _category;

        public ShopPurchaseRule(string category) { _category = category; }

        public static ShopPurchaseRule KioskVariant() =>
            new ShopPurchaseRule("CEntityComponentShopUIProvider::SendShopBuyRequest");

        public static ShopPurchaseRule StandardVariant() =>
            new ShopPurchaseRule("CEntityComponentShoppingProvider::SendStandardItemBuyRequest");

        public override string Id => "shop.purchase:" + _category;
        public override string Category => _category;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var f = BracketFields(line.Message);
            if (!f.ContainsKey("itemName")) return null;
            return new ShopPurchaseRequestedEvent
            {
                ShopName = Get(f, "shopName"),
                ShopId = ParseLong(Get(f, "shopId")),
                ItemName = Get(f, "itemName"),
                Price = ParseDouble(Get(f, "client_price")),
                Quantity = ParseInt(Get(f, "quantity")),
                Currency = Get(f, "currencyType") ?? "UEC",
            };
        }
    }

    /// <summary>
    /// Compra:  ...SendCommodityBuyRequest> ... price[6869.000000] ... quantity[100.000000 cSCU] Cargo Box Data: boxSize[1.000000]
    /// Venta:   ...SendCommoditySellRequest> ... amount[37243.000000] ... quantity[8] ... [boxSize[8] | unitAmount[1]]
    /// </summary>
    public sealed class CommodityTradeRule : LogRule
    {
        private readonly TradeDirection _direction;

        public CommodityTradeRule(TradeDirection direction) { _direction = direction; }

        public override string Id => "commodity." + _direction.ToString().ToLowerInvariant();

        public override string Category => _direction == TradeDirection.Buy
            ? "CEntityComponentCommodityUIProvider::SendCommodityBuyRequest"
            : "CEntityComponentCommodityUIProvider::SendCommoditySellRequest";

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var f = BracketFields(line.Message);
            if (!f.ContainsKey("shopName")) return null;

            string qty = Get(f, "quantity") ?? string.Empty;
            string unit = qty.Contains(" ") ? qty.Substring(qty.IndexOf(' ') + 1) : "box";

            return new CommodityTradeRequestedEvent
            {
                Direction = _direction,
                ShopName = Get(f, "shopName"),
                ShopId = ParseLong(Get(f, "shopId")),
                ResourceGuid = Get(f, "resourceGUID"),
                TotalPrice = ParseDouble(Get(f, _direction == TradeDirection.Buy ? "price" : "amount")),
                Quantity = ParseDouble(qty),
                QuantityUnit = unit,
                BoxSize = ParseDouble(Get(f, "boxSize")),
            };
        }
    }

    /// <summary>
    /// ...RmShopFlowResponse> Received ShopFlowResponse - playerId[..] shopId[..] shopName[..] ... result[Success] type[Buying]
    /// ...RmShopFlowResponse> Shop Flow Response - playerId[..] result[Success]
    /// </summary>
    public sealed class ShopTransactionResultRule : LogRule
    {
        private readonly string _category;

        public ShopTransactionResultRule(string category) { _category = category; }

        public override string Id => "shop.result:" + _category;
        public override string Category => _category;

        public override TelemetryEvent TryParse(in LogLine line)
        {
            var f = BracketFields(line.Message);
            if (!f.ContainsKey("result")) return null;
            return new ShopTransactionResultEvent
            {
                ShopName = Get(f, "shopName"),
                Result = Get(f, "result"),
                TransactionType = Get(f, "type"),
            };
        }
    }
}
