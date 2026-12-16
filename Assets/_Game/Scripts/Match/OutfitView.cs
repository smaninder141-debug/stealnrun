using UnityEngine;

namespace StealAndRun.Match
{
    /// <summary>
    /// The greybox body's clothes, on its Visual: the top (the body capsule) and the trousers, tinted per body with a
    /// property block. Player and pedestrian bodies are built by the same setup code (TECH §8, Outfits), so a clean robber
    /// and a pedestrian in the same outfit are drawn exactly alike. Presentation only, on every machine.
    /// </summary>
    public sealed class OutfitView : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [SerializeField] Renderer top;
        [SerializeField] Renderer legs;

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
            top.SetPropertyBlock(_block);
            _block.SetColor(BaseColor, look.legs);
            legs.SetPropertyBlock(_block);
        }

        /// <summary>
        /// What the renderers really draw, read back from their property blocks (tests and bots). A part nothing was put
        /// on reads as clear black, so it never passes for an outfit.
        /// </summary>
        public Look Rendered()
        {
            var block = new MaterialPropertyBlock();
            top.GetPropertyBlock(block);
            var t = block.GetColor(BaseColor);
            block.Clear();
            legs.GetPropertyBlock(block);
            return new Look(t, block.GetColor(BaseColor));
        }
    }
}
