using UnityEngine;
using UnityEngine.Events;

namespace SubThreeSimple
{
    public class Interactable : MonoBehaviour
    {
        public UnityEvent onUse = new UnityEvent();
        public bool isScrap;
        public ScrapItem scrap = new ScrapItem();
    }
}
