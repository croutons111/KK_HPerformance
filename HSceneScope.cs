using System;
using System.Reflection;
using HarmonyLib;

namespace KK_HPerformance
{
    // キャッシュ3種が共有する「H シーン中」の判定先。
    //   非 VR の H は HSceneProc、VR（KoikatuVR.exe）の H は VRHScene（BaseLoader・HSceneProc は生成しない）。
    //   VRHScene も ChangeAnimator で LoadAnimation→UnloadAssetBundle(force)・LoadAllListText を同じように呼ぶので、
    //   開始/終了の判定に足せばキャッシュがそのまま効く。VRHScene は VR 版 Assembly-CSharp にしか無い＝型は名前で引く
    //   （非 VR では null＝HSceneProc だけ）。
    internal static class HSceneScope
    {
        private static bool _vrResolved;
        private static Type _vrType;

        internal static Type VRType
        {
            get
            {
                // AccessTools.TypeByName は見つからないと HarmonyX が警告を出す＝非 VR で毎回出る。
                // VRHScene は本体（Assembly-CSharp）の型なのでそこだけを探す（無ければ黙って null）。
                if (!_vrResolved) { _vrResolved = true; _vrType = typeof(HSceneProc).Assembly.GetType("VRHScene"); }
                return _vrType;
            }
        }

        // H シーンの開始/終了メソッド（HSceneProc は必須・VRHScene は開始と終了が両方そろうときだけ）。HSceneProc が無ければ null。
        internal static MethodBase[] Starts()   => Pick("Start");
        internal static MethodBase[] Destroys() => Pick("OnDestroy");

        private static bool _vrWarned;

        private static MethodBase[] Pick(string name)
        {
            var a = AccessTools.Method(typeof(HSceneProc), name);
            if (a == null) return null;
            if (VRType == null) return new[] { a };
            var vs = AccessTools.Method(VRType, "Start");
            var vd = AccessTools.Method(VRType, "OnDestroy");
            if (vs == null || vd == null)
            {
                if (!_vrWarned)
                {
                    _vrWarned = true;
                    Plugin.Logger.LogWarning($"[Cache] VRHScene の開始/終了が見つからない（Start={vs != null} OnDestroy={vd != null}）→ VR の H ではキャッシュが効かない。要調査");
                }
                return new[] { a };
            }
            return new[] { a, name == "Start" ? vs : vd };
        }

        // 途中で ON にしたとき用: 今 H シーン中か。
        internal static bool InHNow()
        {
            if (UnityEngine.Object.FindObjectOfType<HSceneProc>() != null) return true;
            return VRType != null && UnityEngine.Object.FindObjectOfType(VRType) != null;
        }

        internal static void Patch(Harmony h, MethodBase[] starts, MethodBase[] destroys, Type owner, string startPrefix, string destroyPostfix)
        {
            foreach (var m in starts)   h.Patch(m, prefix:  new HarmonyMethod(owner, startPrefix));
            foreach (var m in destroys) h.Patch(m, postfix: new HarmonyMethod(owner, destroyPostfix));
        }

        internal static string Label(MethodBase[] starts) => starts != null && starts.Length > 1 ? "HSceneProc+VRHScene" : "HSceneProc";
    }
}
