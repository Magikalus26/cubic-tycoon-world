using UnityEngine;
using UnityEngine.UI;

namespace CubicTycoon
{
    /// <summary>
    /// Lightweight zero-GC Flow / Auto-Wrap LayoutGroup for ingredient cost pills & badges.
    /// Automatically wraps 3-4 ingredient pills onto multiple rows in Large / Portrait iPhone 16e mode
    /// so icons and "8/4" counters NEVER clip or overlap.
    /// </summary>
    [AddComponentMenu("Layout/Flow Layout Group")]
    public class FlowLayoutGroup : LayoutGroup
    {
        public float spacingX = 8f;
        public float spacingY = 6f;

        private float _calculatedHeight;

        public override void CalculateLayoutInputHorizontal()
        {
            base.CalculateLayoutInputHorizontal();
            float maxChildW = 0f;
            for (int i = 0; i < rectChildren.Count; i++)
            {
                float w = LayoutUtility.GetPreferredSize(rectChildren[i], 0);
                if (w <= 0.1f) w = rectChildren[i].sizeDelta.x;
                if (w > maxChildW) maxChildW = w;
            }
            float minW = padding.left + padding.right + maxChildW;
            SetLayoutInputForAxis(minW, minW, -1f, 0f, 0);
        }

        public override void CalculateLayoutInputVertical()
        {
            _calculatedHeight = ComputeFlow(applyPositions: false);
            SetLayoutInputForAxis(_calculatedHeight, _calculatedHeight, -1f, 0f, 1);
        }

        public override void SetLayoutHorizontal()
        {
            ComputeFlow(applyPositions: true);
        }

        public override void SetLayoutVertical()
        {
            ComputeFlow(applyPositions: true);
        }

        private float ComputeFlow(bool applyPositions)
        {
            float containerW = rectTransform.rect.width;
            if (containerW <= 1f) containerW = 420f;
            float maxX = containerW - padding.right;

            float x = padding.left;
            float y = padding.top;
            float rowHeight = 0f;

            for (int i = 0; i < rectChildren.Count; i++)
            {
                RectTransform child = rectChildren[i];
                float w = LayoutUtility.GetPreferredSize(child, 0);
                float h = LayoutUtility.GetPreferredSize(child, 1);
                if (w <= 0.1f) w = Mathf.Max(32f, child.sizeDelta.x);
                if (h <= 0.1f) h = Mathf.Max(24f, child.sizeDelta.y);

                if (x > padding.left && x + w > maxX)
                {
                    x = padding.left;
                    y += rowHeight + spacingY;
                    rowHeight = 0f;
                }

                if (applyPositions)
                {
                    SetChildAlongAxis(child, 0, x, w);
                    SetChildAlongAxis(child, 1, y, h);
                }

                x += w + spacingX;
                if (h > rowHeight) rowHeight = h;
            }

            return y + rowHeight + padding.bottom;
        }
    }
}
