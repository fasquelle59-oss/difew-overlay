namespace Vigie;

public partial class MainWindow
{
    private string? shopPortraitKey;
    private bool shopPortraitBusy;
    private DateTime nextShopPortraitScan;
    private int shopPortraitAttempts;
    private Dictionary<int, HudBounds> previousShopPortraits = [];
    private Dictionary<int, HudBounds> confirmedShopPortraits = [];

    private void ResetShopPortraits(string? key = null)
    {
        if (shopPortraitKey == key) return;
        shopPortraitKey = key;
        previousShopPortraits = [];
        confirmedShopPortraits = [];
        nextShopPortraitScan = default;
        shopPortraitAttempts = 0;
    }

    private IReadOnlyDictionary<int, HudBounds> ShopPortraits(LiveState state, HudBounds game,
        Observation[] shop, IReadOnlyDictionary<string, bool> marks)
    {
        var candidates = shop.Where(card => marks.ContainsKey(card.Id)).ToArray();
        if (candidates.Length == 0 || gameHandle == 0 || shop.Select(offer => offer.Slot).Distinct().Count() != shop.Length ||
            (state.Shop ?? []).Any(offer => offer.SpecialOffer))
        {
            ResetShopPortraits();
            return confirmedShopPortraits;
        }

        string key = string.Join('|', gameHandle, game.Width, game.Height, state.MatchId, state.Round,
            string.Join(',', shop.Select(offer => $"{offer.Slot}:{offer.Id}")), string.Join(',', candidates.Select(offer => offer.Slot)));
        ResetShopPortraits(key);
        if (!shopPortraitBusy && confirmedShopPortraits.Count < candidates.Length &&
            DateTime.UtcNow >= nextShopPortraitScan && Win.RootWindow(Win.GetForegroundWindow()) == gameHandle)
        {
            shopPortraitBusy = true;
            _ = ScanShopPortraits(gameHandle, game.Width, game.Height, key, shop, candidates, hudArt);
        }
        return confirmedShopPortraits;
    }

    private async Task ScanShopPortraits(nint window, int width, int height, string key, Observation[] shop,
        Observation[] candidates, HudCardArt? art)
    {
        try
        {
            if (VisualCapture.WindowClient(window) is not { } frame || frame.PixelWidth != width || frame.PixelHeight != height) return;
            var badges = await Task.Run(() => ShopBadgeLocator.Locate(frame, shop.Length));
            if (closed || shopPortraitKey != key || Win.RootWindow(Win.GetForegroundWindow()) != window) return;
            var matches = new Dictionary<int, HudBounds>();
            if (badges.Length == shop.Length)
            {
                for (int i = 0; i < shop.Length; i++)
                    if (candidates.Contains(shop[i])) matches[shop[i].Slot] = badges[i];
            }
            else if (art is not null)
            {
                var ids = candidates.Where(card => shop.Count(offer => offer.Id == card.Id) == 1).Select(card => card.Id).ToArray();
                var images = await Task.WhenAll(ids.Select(async id => (Id: id, Image: await art.ShopPortrait(id))));
                if (closed || shopPortraitKey != key) return;
                var templates = images.Where(item => item.Image is not null).ToDictionary(item => item.Id, item => item.Image!);
                var portraits = await Task.Run(() => ShopPortraitLocator.Locate(frame, templates));
                foreach (var card in candidates)
                    if (portraits.TryGetValue(card.Id, out var bounds)) matches[card.Slot] = bounds;
            }
            if (closed || shopPortraitKey != key || Win.RootWindow(Win.GetForegroundWindow()) != window) return;
            foreach (var (id, bounds) in matches)
                if (previousShopPortraits.TryGetValue(id, out var previous) &&
                    Math.Abs(previous.X - bounds.X) <= 5 && Math.Abs(previous.Y - bounds.Y) <= 5 &&
                    Math.Abs(previous.Width - bounds.Width) <= 5 && Math.Abs(previous.Height - bounds.Height) <= 7)
                    confirmedShopPortraits[id] = bounds;
            previousShopPortraits = matches;
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.Runtime.InteropServices.ExternalException) { }
        finally
        {
            shopPortraitBusy = false;
            if (shopPortraitKey == key)
                nextShopPortraitScan = DateTime.UtcNow.AddMilliseconds(++shopPortraitAttempts <= 4
                    ? previousShopPortraits.Count > 0 ? 230 : 650
                    : 2400);
        }
    }
}
