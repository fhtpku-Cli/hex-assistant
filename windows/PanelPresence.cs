using System;
using System.Drawing;

namespace HexAssistant {
    // 仅撤回已确认的提示。边框仍在不能证明文字、选项或商店状态仍有效。
    internal static class PanelPresence {
        internal static bool Missing(Bitmap canvas, Rectangle[] regions, bool buttons = false) {
            if (canvas == null || regions == null || regions.Length == 0) return true;
            int width = canvas.Width, height = canvas.Height;
            foreach (Rectangle r in regions) {
                if (r.X < 0 || r.Y < 0 || r.Width <= 0 || r.Height <= 0 ||
                    r.Width > width - r.X || r.Height > height - r.Y) return true;

                if (buttons && PanelLocator.HollowButton(r,width,(x,y)=>canvas.GetPixel(x,y).ToArgb())) return true;
                // Locate 允许贴边，只有画布内存在相邻像素的边才能比较。
                if (r.Left > 0 && LostEdge(canvas, buttons, r.Left, r.Top, r.Height, -1, 0)) return true;
                if (r.Right < width && LostEdge(canvas, buttons, r.Right - 1, r.Top, r.Height, 1, 0)) return true;
                if (r.Top > 0 && LostEdge(canvas, buttons, r.Left, r.Top, r.Width, 0, -1)) return true;
                if (r.Bottom < height && LostEdge(canvas, buttons, r.Left, r.Bottom - 1, r.Width, 0, 1)) return true;
            }
            return false;
        }

        // 沿边均匀取七对像素。纹理框沿用定位器的通道差阈值，允许局部断边。
        // 纯色框也可能与画布颜色很近，此时按定位器的同色边、异色外沿判定。
        static bool LostEdge(Bitmap canvas, bool buttons, int x, int y, int length, int dx, int dy) {
            int strong = 0, first = 0, direction = 0;
            bool solid = true;
            for (int i = 1; i <= 7; i++) {
                int offset = length * i / 8;
                int sx = x + (dx == 0 ? offset : 0);
                int sy = y + (dy == 0 ? offset : 0);
                Color inside = canvas.GetPixel(sx, sy), outside = canvas.GetPixel(sx + dx, sy + dy);
                if (buttons) direction += PanelLocator.ButtonContrast(inside.ToArgb(),outside.ToArgb());
                if (i == 1) first = inside.ToArgb();
                solid &= inside.ToArgb() == first && first != outside.ToArgb();
                if (Math.Abs(inside.R - outside.R) > 32 || Math.Abs(inside.G - outside.G) > 32 ||
                    Math.Abs(inside.B - outside.B) > 32) strong++;
                if (strong >= 4) return false;
            }
            return !solid && Math.Abs(direction)<6;
        }
    }
}
