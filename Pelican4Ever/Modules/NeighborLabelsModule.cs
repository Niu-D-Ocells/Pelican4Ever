using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Pelican4Ever.Core.Players;
using Pelican4Ever.Framework;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;

namespace Pelican4Ever.Modules;

public sealed class NeighborLabelsModule : IModule
{
    public string Name => "NeighborLabels";
    public ModuleSide Side => ModuleSide.Client;

    private readonly Dictionary<long, (string Name, SpriteFont Font, string Text, Vector2 Size)> labels = new();

    public void Register(ModContext context)
    {
        context.Helper.Events.Display.RenderedWorld += Draw;
        context.Helper.Events.GameLoop.ReturnedToTitle += (_, _) => labels.Clear();
        context.Helper.Events.Multiplayer.PeerDisconnected += (_, e) => labels.Remove(e.Peer.PlayerID);
    }

    private void Draw(object? sender, RenderedWorldEventArgs e)
    {
        if (!Context.IsWorldReady || !Context.IsMultiplayer || Game1.fadeToBlack || Game1.isWarping
            || Game1.smallFont == null || Game1.fadeToBlackRect == null)
            return;

        var location = Game1.currentLocation;
        var view = Game1.viewport;
        var screen = new Rectangle(view.X, view.Y, view.Width, view.Height);
        bool inEvent = Game1.eventUp || Game1.CurrentEvent != null;
        foreach (Farmer farmer in location.farmers)
        {
            long id = farmer.UniqueMultiplayerID;
            if (!NeighborLabel.Visible(Game1.player.UniqueMultiplayerID, id, farmer.currentLocation == location,
                screen.Intersects(farmer.GetBoundingBox()), farmer.hidden.Value || farmer.IsEmoting, inEvent))
                continue;

            string name = string.IsNullOrWhiteSpace(farmer.displayName) ? farmer.Name : farmer.displayName;
            if (string.IsNullOrWhiteSpace(name))
                continue;
            if (!labels.TryGetValue(id, out var label) || label.Name != name || label.Font != Game1.smallFont)
            {
                string text = NeighborLabel.Shorten(name.ReplaceLineEndings(" "));
                labels[id] = label = (name, Game1.smallFont, text, Game1.smallFont.MeasureString(text));
            }

            Vector2 pos = farmer.getLocalPosition(Game1.viewport);
            int offset = farmer.isRidingHorse() ? 116 : farmer.IsSitting() ? 60 : 84;
            int x = (int)(pos.X + 32 - label.Size.X / 2);
            int y = (int)(pos.Y - offset - label.Size.Y + farmer.yJumpOffset);
            e.SpriteBatch.Draw(Game1.fadeToBlackRect, new Rectangle(x - 5, y - 2,
                (int)label.Size.X + 10, (int)label.Size.Y + 4), Color.Black * 0.78f);
            e.SpriteBatch.DrawString(label.Font, label.Text, new Vector2(x, y), Color.White);
        }
    }
}
