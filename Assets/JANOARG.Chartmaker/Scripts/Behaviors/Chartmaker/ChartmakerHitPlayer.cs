using JANOARG.Shared.Data.ChartInfo;
using JANOARG.Chartmaker.Utils;
using Unity.Collections;
using UnityEngine;
using UnityEngine.Serialization;

namespace JANOARG.Chartmaker.Behaviors.Chartmaker
{
    public class ChartmakerHitPlayer : MonoBehaviour
    {
        public HitObjectManager CurrentHit;
        public SpriteRenderer SimultaneousIndicator;
        public MeshRenderer     Renderer;
        [FormerlySerializedAs("IndicatohRenderers")] 
        public MeshRenderer[] IndicatorRenderers;

        public MeshRenderer HoldTail;
        public MeshRenderer FlickEmblem;

        MeshFilter _HoldTailFilter;
        MeshFilter _FlickEmblemFilter;

        public Transform HitObjectPosition;

        [SerializeField] [ReadOnly]
        private ulong Uuid;

        public void OnDestroy()
        {
            if (HoldTail)
                Destroy(HoldTail.gameObject);
            if (FlickEmblem)
                Destroy(FlickEmblem.gameObject);
        }

        public void UpdateObjects(HitObjectManager hit, int sortingOrder) 
        {
            CurrentHit = hit;
            Uuid = hit.Uuid;
            transform.localPosition = hit.Position;
            transform.localRotation = hit.Rotation;

            if (Renderer.sortingOrder != sortingOrder)
                Renderer.sortingOrder = sortingOrder;
            if (SimultaneousIndicator != null && SimultaneousIndicator.sortingOrder != sortingOrder + 1)
                SimultaneousIndicator.sortingOrder = sortingOrder + 1;
            if (HoldTail != null && HoldTail.sortingOrder != sortingOrder)
                HoldTail.sortingOrder = sortingOrder;
            if (FlickEmblem != null && FlickEmblem.sortingOrder != sortingOrder)
                FlickEmblem.sortingOrder = sortingOrder;

            HitStyleManager style = PlayerView.main.Manager.PalleteManager.GetHitStyle(
                hit.Current.StyleUuid,
                hit.Current.StyleIndex);
            bool visible = style != null;

            Material material = null, mainMaterial, highlightMaterial = null;
            mainMaterial = visible ? style.NormalMaterial : null;

            switch (hit.Current.Type)
            {
                case HitObject.HitType.Normal:
                    Renderer.transform.localScale = new (hit.Length - .5f, .5f, .5f);
            
                    IndicatorRenderers[0].transform.localScale    = IndicatorRenderers[1].transform.localScale = new (.25f, .5f, .5f);
                    IndicatorRenderers[0].transform.localPosition = new (hit.Length / 2 + .125f, 0, 0);
                    IndicatorRenderers[1].transform.localPosition = -IndicatorRenderers[0].transform.localPosition;
            
                    material = visible 
                        ? style.NormalMaterial : null;
                    highlightMaterial = visible 
                        ? style.NormalHighlightGlowMaterial : null;
                
                    break;
            
                case HitObject.HitType.Catch:
                    Renderer.transform.localScale = new (hit.Length, .25f, .25f);
                
                    IndicatorRenderers[0].transform.localScale    = IndicatorRenderers[1].transform.localScale = new (.25f, .5f, .5f);
                    IndicatorRenderers[0].transform.localPosition = new (hit.Length / 2 + .125f, 0, 0);
                
                    IndicatorRenderers[1].transform.localPosition = -IndicatorRenderers[0].transform.localPosition;
                
                    material = visible 
                        ? style.CatchMaterial : null;
                    highlightMaterial = visible 
                        ? style.CatchHighlightGlowMaterial : null;
                
                    break;
            }

            if (Renderer.sharedMaterial != material)
            {
                Renderer.enabled = material;
                Renderer.sharedMaterial = material;
            
                foreach (MeshRenderer ind in IndicatorRenderers) 
                {
                    ind.enabled = Renderer.enabled;
                    ind.sharedMaterial = mainMaterial;
                }
            }

            if (hit.HoldMesh && visible)
            {
                if (!HoldTail)
                {
                    HoldTail = Instantiate(PlayerView.main.HoldMeshSample, transform.parent);
                    _HoldTailFilter = HoldTail.GetComponent<MeshFilter>();
                }
                if (HoldTail.sortingOrder != sortingOrder)
                    HoldTail.sortingOrder = sortingOrder;

                if (!HoldTail.gameObject.activeSelf)
                    HoldTail.gameObject.SetActive(true);

                HoldTail.sharedMaterial = style.HoldTailMaterial;
                _HoldTailFilter.sharedMesh = hit.HoldMesh;
            }
            else if (HoldTail && HoldTail.gameObject.activeSelf)
            {
                // Hidden, not destroyed — notes cross in and out of range constantly while
                // scrubbing, and the flick emblem below already works this way.
                HoldTail.gameObject.SetActive(false);
            }
            
            if (hit.IsSimultaneous && hit.TimeStart >= PlayerView.main.CurrentTime && visible)
            {
                SimultaneousIndicator.gameObject.SetActive(true);
                SimultaneousIndicator.sharedMaterial = highlightMaterial;
            }
            else
            {
                SimultaneousIndicator.gameObject.SetActive(false);
            }

            if (hit.Current.Flickable) 
            { 
                if (!FlickEmblem) {
                    FlickEmblem = Instantiate(PlayerView.main.HoldMeshSample, transform);
                    _FlickEmblemFilter = FlickEmblem.GetComponent<MeshFilter>();
                } 
            
                
                FlickEmblem.gameObject.SetActive(true);
                FlickEmblem.sharedMaterial = mainMaterial;
                FlickEmblem.transform.eulerAngles = PlayerView.main.MainCamera.transform.eulerAngles;
            
                bool directional = float.IsFinite(hit.Current.FlickDirection);
            
                _FlickEmblemFilter.sharedMesh = directional 
                    ? PlayerView.main.ArrowFlickIndicator : PlayerView.main.FreeFlickIndicator;
            
                if (directional)
                    FlickEmblem.transform.Rotate(Vector3.back * hit.Current.FlickDirection);
                else
                {
                    // Only the free-flick emblem needs screen-space endpoints, so the two
                    // projections stay in this branch instead of running for every note.
                    Vector2 camStart = PlayerView.main.MainCamera.WorldToScreenPoint(IndicatorRenderers[0].transform.position);
                    Vector2 camEnd = PlayerView.main.MainCamera.WorldToScreenPoint(IndicatorRenderers[1].transform.position);

                    FlickEmblem.transform.Rotate(Vector3.forward * Vector2.SignedAngle(Vector2.right, camEnd - camStart));
                }
            }
            else 
            {
                if (FlickEmblem)
                    FlickEmblem.gameObject.SetActive(false); // hide, don't destroy yet
            }
        }
    }
}