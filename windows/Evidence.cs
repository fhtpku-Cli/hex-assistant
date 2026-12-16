using System;
using System.Collections.Generic;
using System.Drawing;

namespace HexAssistant {
    // 证据状态机：把逐帧的画面读数压成一份可信任的当前局面。
    // 硬边界：连续两帧身份 / 读数一致才确认（首帧立即隐藏）；已选只认 Chosen 帧的完整正向记录；
    // 不从消失、点击或属性变化猜测；断线 / 换局清空；不补选；只有 Cards / Shop 可 Ready。
    public sealed class Evidence {
        private string[] _chosen = new string[0];
        private string _session = null;
        private string _champion = null;
        private string _sig = null;      // 上一帧身份 / 读数签名（不含金币）
        private int _streak = 0;          // 连续一致帧数
        private bool _paused = false;     // 已选证据冲突：暂停，直到出现新的完整证据
        private bool _blocked = false;    // 当前签名内容缺失或不合法

        public Evidence() { Reset(); }

        public void Reset() {
            _chosen = new string[0];
            _session = null;
            _champion = null;
            _sig = null;
            _streak = 0;
            _paused = false;
            _blocked = false;
        }

        private static string Clean(string name) {
            return name == null ? "" : name.Trim();
        }

        private static string[] Copy(string[] src) {
            if (src == null) return new string[0];
            string[] r = new string[src.Length];
            Array.Copy(src, r, src.Length);
            return r;
        }

        // 规范化名字并判完整性：缺失、空白、重复都算不完整（返回 null）。
        private static string[] CompleteNames(Frame f) {
            string[] names = f.Names ?? new string[0];
            if (names.Length == 0) return null;
            string[] outNames = new string[names.Length];
            HashSet<string> seen = new HashSet<string>();
            for (int i = 0; i < names.Length; i++) {
                string n = Clean(names[i]);
                if (n.Length == 0) return null;
                if (!seen.Add(n)) return null;
                outNames[i] = n;
            }
            return outNames;
        }

        private static int NonEmptyAnchors(Frame f) {
            if (f.Anchors == null) return 0;
            int n = 0;
            for (int i = 0; i < f.Anchors.Length; i++)
                if (f.Anchors[i].Width > 0 && f.Anchors[i].Height > 0) n++;
            return n;
        }

        private static Frame CloneFrame(Frame f) {
            Frame c = new Frame();
            if (f == null) return c;
            c.Phase = f.Phase;
            c.Names = Copy(f.Names);
            c.Anchors = f.Anchors == null ? new Rectangle[0] : (Rectangle[])f.Anchors.Clone();
            c.Remaining = f.Remaining;
            c.Tier = f.Tier ?? "";
            return c;
        }

        private static Player ClonePlayer(Player p) {
            Player c = new Player();
            if (p == null) return c;
            c.Session = p.Session ?? "";
            c.Champion = p.Champion ?? "";
            c.Level = p.Level;
            c.Gold = p.Gold;
            c.Items = p.Items == null ? new int[0] : (int[])p.Items.Clone();
            c.ExpectedPicks = p.ExpectedPicks;
            return c;
        }

        private Snapshot Build(Frame frame, Player player, bool ready) {
            Snapshot s = new Snapshot();
            s.Phase = frame == null ? Phase.Quiet : frame.Phase;
            s.Chosen = Copy(_chosen);
            s.Ready = ready;
            s.Current = CloneFrame(frame);
            s.Player = ClonePlayer(player);
            return s;
        }

        private void ClearEvidence() {
            _chosen = new string[0];
            _sig = null;
            _streak = 0;
            _paused = false;
            _blocked = false;
        }

        private static string SigOf(Frame f, Player p, string[] names) {
            string ns = names == null ? "" : string.Join("\u0001", names);
            string an = "";
            if (f.Anchors != null)
                for (int i = 0; i < f.Anchors.Length; i++)
                    an += f.Anchors[i].X + "," + f.Anchors[i].Y + "," + f.Anchors[i].Width + "," + f.Anchors[i].Height + ";";
            string items = p.Items == null ? "" : string.Join(",", p.Items);
            // 金币不停变化，不加入签名。
            return f.Phase.ToString() + "|" + ns + "|" + f.Remaining + "|" + (f.Tier ?? "")
                + "|" + an + "|L" + p.Level + "|I" + items + "|E" + p.ExpectedPicks;
        }

        private static bool IsSubset(string[] small, string[] big) {
            if (small == null || small.Length == 0) return true;
            for (int i = 0; i < small.Length; i++) {
                bool found = false;
                for (int j = 0; j < big.Length; j++) if (small[i] == big[j]) { found = true; break; }
                if (!found) return false;
            }
            return true;
        }

        public Snapshot Step(Frame frame, Player player) {
            if (frame == null || player == null) {
                ClearEvidence();
                return Build(frame, player, false);
            }

            string session = player.Session ?? "";
            string champion = player.Champion ?? "";

            // 换局 / 失联：会话或英雄变了 -> 清空全部证据，不串局。
            bool switched = false;
            if (_session != null && session != _session) switched = true;
            if (_champion != null && champion != _champion) switched = true;
            if (session.Length == 0 || champion.Length == 0) switched = true;
            if (switched) ClearEvidence();
            _session = session;
            _champion = champion;
            if (session.Length == 0 || champion.Length == 0) return Build(frame, player, false);

            if (frame.Phase == Phase.Quiet) {
                // 静默画面不参与确认，也不算变更：保留已确认的已选。
                _sig = null;
                _streak = 0;
                return Build(frame, player, false);
            }

            string[] names = null;
            bool blocked = false;
            if (frame.Phase == Phase.Cards) {
                names = CompleteNames(frame);
                blocked = names == null || names.Length != 3 || frame.Remaining < 0 || NonEmptyAnchors(frame) != 3;
            } else if (frame.Phase == Phase.Chosen) {
                names = CompleteNames(frame);
                blocked = names == null;
            } else if (frame.Phase == Phase.Shop) {
                names = CompleteNames(frame);
                // 商店无卡名：Phase.Shop + 恰好 1 个非空矩形锚点 = 开店的正向证据。
                blocked = NonEmptyAnchors(frame) != 1;
            }

            string sig = SigOf(frame, player, names);
            if (_sig != null && _sig == sig) _streak++;
            else { _sig = sig; _streak = 1; }
            _blocked = blocked;
            bool settled = _streak >= 2 && !blocked;

            // 已选：只认 Chosen 帧的完整正向记录，数量必须与 ExpectedPicks 一致。
            if (frame.Phase == Phase.Chosen && names != null) {
                if (names.Length == player.ExpectedPicks && player.ExpectedPicks > 0 && IsSubset(_chosen, names)) {
                    if (settled) { _chosen = Copy(names); _paused = false; }
                } else if (settled) {
                    // 数量对得上或新增时仍不含之前确认的已选 -> 冲突：暂停，不沿用旧证据。
                    _paused = true;
                    _chosen = new string[0];
                }
            }

            bool ready = false;
            if (!_paused && settled) {
                if (frame.Phase == Phase.Cards) {
                    ready = _chosen.Length == player.ExpectedPicks && !Overlaps(names, _chosen);
                } else if (frame.Phase == Phase.Shop) {
                    ready = _chosen.Length == player.ExpectedPicks;
                }
            }
            return Build(frame, player, ready);
        }

        private static bool Overlaps(string[] names, string[] chosen) {
            for (int i = 0; i < names.Length; i++)
                for (int j = 0; j < chosen.Length; j++)
                    if (names[i] == chosen[j]) return true;
            return false;
        }
    }
}
