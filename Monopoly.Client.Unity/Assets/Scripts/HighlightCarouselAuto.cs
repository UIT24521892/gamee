using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class HighlightCarouselAuto : MonoBehaviour, IBeginDragHandler, IEndDragHandler
{
    [Header("References")]
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private RectTransform content;
    [SerializeField] private RectTransform viewport;

    [Header("Settings")]
    [SerializeField] private float autoSlideInterval = 3f;
    [SerializeField] private float snapSpeed = 10f;

    private int currentIndex = 0;
    private int slideCount = 0;
    private Coroutine autoCoroutine;
    private Coroutine snapCoroutine;
    private bool isDragging = false;

    private void Awake()
    {
        if (scrollRect == null)
            scrollRect = GetComponent<ScrollRect>();

        if (content == null && scrollRect != null)
            content = scrollRect.content;

        if (viewport == null && scrollRect != null)
            viewport = scrollRect.viewport;

        if (content != null)
            slideCount = content.childCount;

        if (scrollRect != null)
        {
            scrollRect.horizontal = true;
            scrollRect.vertical = false;
        }
    }

    private void OnEnable()
    {
        autoCoroutine = StartCoroutine(AutoSlideRoutine());
    }

    private void OnDisable()
    {
        if (autoCoroutine != null)
            StopCoroutine(autoCoroutine);

        if (snapCoroutine != null)
            StopCoroutine(snapCoroutine);
    }

    public void OnBeginDrag(PointerEventData eventData)
    {
        isDragging = true;

        if (snapCoroutine != null)
        {
            StopCoroutine(snapCoroutine);
            snapCoroutine = null;
        }
    }

    public void OnEndDrag(PointerEventData eventData)
    {
        isDragging = false;
        SnapToNearestSlide();
    }

    private IEnumerator AutoSlideRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(autoSlideInterval);

            if (!isDragging && slideCount > 1)
            {
                int nextIndex = currentIndex + 1;

                if (nextIndex >= slideCount)
                    nextIndex = 0;

                GoToSlide(nextIndex);
            }
        }
    }

    private void SnapToNearestSlide()
    {
        if (content == null || viewport == null || slideCount <= 0)
            return;

        float slideWidth = viewport.rect.width;
        float currentX = Mathf.Abs(content.anchoredPosition.x);

        currentIndex = Mathf.RoundToInt(currentX / slideWidth);
        currentIndex = Mathf.Clamp(currentIndex, 0, slideCount - 1);

        GoToSlide(currentIndex);
    }

    private void GoToSlide(int index)
    {
        if (content == null || viewport == null || slideCount <= 0)
            return;

        currentIndex = Mathf.Clamp(index, 0, slideCount - 1);

        float targetX = -currentIndex * viewport.rect.width;

        if (snapCoroutine != null)
            StopCoroutine(snapCoroutine);

        snapCoroutine = StartCoroutine(SmoothMoveTo(targetX));
    }

    private IEnumerator SmoothMoveTo(float targetX)
    {
        if (scrollRect != null)
            scrollRect.velocity = Vector2.zero;

        Vector2 targetPosition = new Vector2(targetX, 0);

        while (Vector2.Distance(content.anchoredPosition, targetPosition) > 0.5f)
        {
            content.anchoredPosition = Vector2.Lerp(
                content.anchoredPosition,
                targetPosition,
                Time.deltaTime * snapSpeed
            );

            yield return null;
        }

        content.anchoredPosition = targetPosition;
        snapCoroutine = null;
    }
}