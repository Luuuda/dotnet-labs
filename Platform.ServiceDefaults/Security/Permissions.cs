namespace Platform.ServiceDefaults.Security;

/// <summary>
/// Лаб. 09, Частина 3: permissions (scopes Resource Server-ів Keycloak) — таблиця 6 методички.
/// orders-api = Бронювання (booking-api), products-api = Каталог (catalog-api), payments-api = Платежі (payments-api).
/// Ті самі рядки — імена політик авторизації в сервісах і аргументи атрибута [RequirePermission].
/// </summary>
public static class Permissions
{
    public static class Orders
    {
        public const string ResourceServer = "orders-api";
        public const string Read = "orders:read";
        public const string Create = "orders:create";
        public const string Update = "orders:update";
        public const string Delete = "orders:delete";
        public const string Approve = "orders:approve";
        public static readonly string[] All = [Read, Create, Update, Delete, Approve];
    }

    public static class Products
    {
        public const string ResourceServer = "products-api";
        public const string Read = "products:read";
        public const string Create = "products:create";
        public const string Update = "products:update";
        public const string Delete = "products:delete";
        public const string Publish = "products:publish";
        public static readonly string[] All = [Read, Create, Update, Delete, Publish];
    }

    public static class Payments
    {
        public const string ResourceServer = "payments-api";
        public const string Read = "payments:read";
        public const string Process = "payments:process";
        public const string Refund = "payments:refund";
        public static readonly string[] All = [Read, Process, Refund];
    }

    /// <summary>Resource Server, якому належить permission: «orders:update» → «orders-api».</summary>
    public static string ResourceServerOf(string permission) => permission.Split(':')[0] + "-api";
}

/// <summary>
/// Лаб. 09, Частина 2: OAuth-scopes IdentityServer (ApiScope). <c>orders_api</c> — scope ресурсу «загалом»
/// (як у методичці для postman / aggregator_service), <c>orders.read</c> / <c>orders.write</c> — гранульовані.
/// </summary>
public static class Scopes
{
    public const string OrdersApi = "orders_api";
    public const string OrdersRead = "orders.read";
    public const string OrdersWrite = "orders.write";
    public const string ProductsApi = "products_api";
    public const string ProductsRead = "products.read";
    public const string ProductsWrite = "products.write";
    public const string ReviewsApi = "reviews_api";
    public const string PaymentsApi = "payments_api";
}
