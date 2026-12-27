namespace Janaki.Proofs.SyntheticComponents.Components.Billing;

public static class BillingChecks
{
    public static int Run()
    {
        var checks = new Counter();
        CheckCatalogue(checks);
        CheckAdding(checks);
        CheckValidation(checks);
        CheckLimits(checks);
        CheckResetAndIsolation(checks);
        return checks.Total + BillingV7Checks.Run() + BillingV8Checks.Run() + BillingV9Checks.Run() + BillingV10Checks.Run() + BillingV11Checks.Run();
    }

    private static void CheckCatalogue(Counter count)
    {
        var service = NewService();
        count.Check(service.Catalogue.Count == 4, "four fictional items");
        count.Check(service.Catalogue.Single(item => item.Code == "T01").UnitPrice == 500.00m, "consultation fixture");
        count.Check(service.Catalogue.All(item => item.UnitPrice > 0), "positive prices");
        count.Check(service.View().Lines.Count == 0, "initial blank draft");
        count.Check(service.View().Total == 0.00m, "initial zero total");
    }

    private static void CheckAdding(Counter count)
    {
        var service = NewService();
        count.Check(service.Add("T01", 2) == BillingDraftIssue.None, "add fictional consultation");
        count.Check(service.View().Total == 1000.00m, "decimal quantity arithmetic");
        count.Check(service.Add("T04", 3) == BillingDraftIssue.None, "second item");
        count.Check(service.View().Total == 1900.00m, "combined total");
        count.Check(service.Add("T01", 1) == BillingDraftIssue.None, "combine repeated item");
        count.Check(service.View().Lines.Count == 2, "distinct line count");
        count.Check(service.View().ItemCount == 6, "total units");
        count.Check(service.View().Total == 2400.00m, "repeated quantity total");
    }

    private static void CheckValidation(Counter count)
    {
        var service = NewService();
        count.Check(service.Add("T01", 1) == BillingDraftIssue.None, "baseline line");
        count.Check(service.Add("invalid", 1) == BillingDraftIssue.UnknownItem, "unknown item fails closed");
        count.Check(service.Add(null, 1) == BillingDraftIssue.UnknownItem, "null item fails closed");
        count.Check(service.Add("T01", 0) == BillingDraftIssue.InvalidQuantity, "zero rejected");
        count.Check(service.Add("T01", -1) == BillingDraftIssue.InvalidQuantity, "negative rejected");
        count.Check(service.Add("T01", int.MaxValue) == BillingDraftIssue.InvalidQuantity, "extreme quantity rejected");
        count.Check(service.View().ItemCount == 1 && service.View().Total == 500.00m, "failed adds retain draft");
    }

    private static void CheckLimits(Counter count)
    {
        var service = NewService();
        count.Check(service.Add("T03", 10) == BillingDraftIssue.None, "maximum quantity accepted");
        count.Check(service.View().Total == 20000.00m, "maximum amount exact");
        count.Check(service.Add("T03", 1) == BillingDraftIssue.QuantityLimit, "combined quantity capped");
        count.Check(service.View().Lines.Single().Quantity == 10, "limit rejection retains line");
        count.Check(service.Remove("T04") == BillingDraftIssue.LineNotFound, "missing line removal rejected");
        count.Check(service.Remove("T03") == BillingDraftIssue.None, "existing line removed");
        count.Check(service.View().Total == 0m, "removal updates total");
    }

    private static void CheckResetAndIsolation(Counter count)
    {
        var service = NewService();
        service.Add("T02", 2);
        var preview = service.View();
        service.Add("T02", 1);
        count.Check(preview.Total == 3000m && preview.Lines.Single().Quantity == 2, "review snapshot isolated");
        count.Check(NewService().View().Total == 0m, "fresh service independent");
        service.Reset();
        count.Check(service.View().Lines.Count == 0, "reset clears lines");
        count.Check(preview.Total == 3000m, "reset does not change prior snapshot");
    }

    private static BillingDraftService NewService() =>
        new BillingDraftService(new BillingFixtureCatalogue(), new InMemoryBillingDraftRepository());

    private sealed class Counter
    {
        public int Total { get; private set; }

        public void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException($"Billing proof assertion failed: {description}");
            Total++;
        }
    }
}

