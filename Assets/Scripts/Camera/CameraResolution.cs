using UnityEngine;

namespace ETModel
{
    [RequireComponent(typeof(Camera))]
    public class CameraResolution : MonoBehaviour
    {
        private Camera TargetCamera;
        [SerializeField]
        private bool isLandscape = false;
        [SerializeField]
        private bool enableHeight = true;
        [SerializeField]
        private bool enableWidth;
        [SerializeField, Tooltip("是否使用相機的Rect進行運算")]
        private bool useCameraRect = false;

        private Rect defaultRect;

        private  readonly Rect DefaultRect = new Rect(0, 0, 1, 1);
        private const float Landscape_Aspect_Target = 1.7778f;
        private const float Portrait_Aspect_Target = 0.5625f;

        private void Awake()
        {
            TargetCamera = GetComponent<Camera>();

            defaultRect = useCameraRect ? TargetCamera.rect : DefaultRect;

            CheckResolution();
        }

        private void Update()
        {
            CheckResolution();
        }

        private void OnDestroy()
        {
            TargetCamera = null;
        }

        private void CheckResolution() {
            if (TargetCamera == null)
                return;

            //取得值，使用預設值的Rect或相機本身的Rect
            Rect newRect = defaultRect;
            float targetAspect = isLandscape ? Landscape_Aspect_Target : Portrait_Aspect_Target;
            float nowAspect = (float)Screen.width / Screen.height;
            if (nowAspect > targetAspect) {
                //比較寬，處理左右兩側黑邊
                if (enableWidth) {
                    //有啟用影響左右兩側時才計算黑邊
                    float targetWidthPixel = Screen.height * targetAspect; //目標像素寬度
                    newRect.width = targetWidthPixel / Screen.width; //得出Rect寬度
                    newRect.x = (1 - newRect.width) * 0.5f; //置中處理
                }
            } else {
                //比較高，處理頂底兩側黑邊
                if (enableHeight) {
                    //有啟用影響上下兩側時才計算黑邊
                    float targetHeightPixel = Screen.width / targetAspect; //目標像素高度
                    newRect.height = targetHeightPixel / Screen.height; //得出Rect高度
                    newRect.y = (1 - newRect.height) * 0.5f; //置中處理
                }
            }
            //設定回相機
            TargetCamera.rect = newRect;
        }

        /// <summary>
        /// 切換螢幕方向
        /// </summary>
        public void SwitchScreenOrientation(bool isLandscape = true)
        {
            this.isLandscape = isLandscape;
            SetWidth(!isLandscape);
        }
        /// <summary>
        /// 設定1920*1080 (目前只有JSG2、3、4用到)
        /// </summary>
        /// <param name="isOpen"></param>
        public void SetWidth(bool isOpen) 
        {
            enableWidth = isOpen;
        }
    }
}
