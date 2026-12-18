using System;
using System.Drawing;
using System.Text.RegularExpressions;

namespace HexAssistant {
    public sealed partial class RegionReader {
        // 仅识别明确独立的计数标志。缺行的“已选强化”完整名单不能降格为数量证据。
        internal int ReadBadge(Bitmap image) {
            if (engine == null || image == null || image.Width > 4096 || image.Height > 4096) return -1;
            try {
                var words = Recognize(image);
                if (words.Count != 1) return -1;
                Match m = Regex.Match(words[0].Text, "^已选数量[:：]?([1-9])$");
                return m.Success ? m.Groups[1].Value[0] - '0' : -1;
            } catch (Exception) { return -1; }
        }
    }
}
