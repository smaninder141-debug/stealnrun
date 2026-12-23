using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// The body's clothes, on its Visual: the top (torso and sleeves) and the trousers (hips and legs), tinted per body
    /// with a property block on each part's first material (the cloth; shoes, hands and the head keep their own). Player and pedestrian bodies are built by the same setup code (TECH §8, Outfits), so a clean robber
    /// and a pedestrian in the same outfit are drawn exactly alike. Presentation only, on every machine.
    /// </summary>
    public sealed class OutfitView : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] Renderer top;
        [SerializeField] Renderer legs;
        [SerializeField] Renderer[] topParts = new Renderer[0];   // drawn in the top's colour too (the sleeves)
        [SerializeField] Renderer[] legParts = new Renderer[0];   // drawn in the trousers' colour too (the legs)

        MaterialPropertyBlock _block;
        bool _shown;
        Look _look;

        /// <summary>The look last put on the renderers (default until the first <see cref="Show"/>).</summary>
        public Look Shown => _look;
        public Renderer Top => top;
        public Renderer Legs => legs;

        public void Show(Look look)
        {
            if (_shown && look == _look) return;
            _shown = true;
            _look = look;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(BaseColor, look.top);
            top.SetPropertyBlock(_block, 0);
            foreach (var r in topParts) r.SetPropertyBlock(_block, 0);
            _block.SetColor(BaseColor, look.legs);
            legs.SetPropertyBlock(_block, 0);
            foreach (var r in legParts) r.SetPropertyBlock(_block, 0);
        }

        /// <summary>
        /// What the renderers really draw, read back from their property blocks (tests and bots). A part nothing was put
        /// on reads as clear black, so it never passes for an outfit.
        /// </summary>
        public Look Rendered()
        {
            var block = new MaterialPropertyBlock();
            top.GetPropertyBlock(block, 0);
            var t = block.GetColor(BaseColor);
            block.Clear();
            legs.GetPropertyBlock(block, 0);
            return new Look(t, block.GetColor(BaseColor));
        }
    }
}
