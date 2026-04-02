using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using ZXing;
using TMPro;

/// <summary>
/// 手機端 — QR Code 掃描連線版
///
/// 【設置步驟】
/// 1. 安裝 ZXing.Net（QR Code 解碼函式庫）：
///    - 到 https://github.com/micjahn/ZXing.Net/releases 下載
///      zxing.unity.dll（Unity 專用版本）
///    - 放到 Assets/Plugins/ 資料夾
///    - 或用 Unity Package Manager 搜尋 "ZXing"
///
/// 2. 在 Player Settings 開啟相機權限：
///    - Android：Internet Access = Require
///    - iOS：Privacy - Camera Usage Description 填寫說明文字
///
/// 3. 建立 UI（Canvas Screen Space Overlay）：
///    Canvas
///    ├─ ScanPanel（掃描中畫面）
///    │   ├─ RawImage（命名 CameraFeed，全螢幕，顯示相機畫面）
///    │   ├─ Image（取景框裝飾，選填）
///    │   └─ Text（命名 ScanHintText，提示文字）
///    └─ ConnectedPanel（連線後畫面）
///        ├─ Text（命名 StatusText）
///        └─ Button（重新掃描按鈕，onClick → StartScanning()）
///
/// 4. 掛載此腳本到 GyroManager GameObject，拖入上述 UI 元件
/// </summary>
public class GyroSenderQR : MonoBehaviour
{
    [Header("網路設定")]
    public int sendRate = 30;

    [Header("UI 元件")]
    public RawImage cameraFeed;          // 顯示相機畫面
    public GameObject scanPanel;         // 掃描中的 Panel
    public GameObject connectedPanel;    // 連線後的 Panel
    public TMP_Text statusText;
    public TMP_Text scanHintText;
    public Button rescanButton;

    // ---------- 連線狀態 ----------
    private string serverIP = "";
    private int serverPort = 9999;
    private bool isConnected = false;

    // ---------- 相機 & 掃描 ----------
    private WebCamTexture camTexture;
    private bool isScanning = false;
    private float scanTimer = 0f;
    private float scanInterval = 0.3f;   // 每 0.3 秒嘗試解碼一次（省電）

    // ---------- 陀螺儀 ----------
    private UdpClient sendUdp;
    private Gyroscope gyro;
    private bool useGyro;
    private float sendInterval;
    private float sendTimer;

    void Start()
    {
        sendInterval = 1f / sendRate;
        sendUdp = new UdpClient();

        // 陀螺儀初始化
        if (SystemInfo.supportsGyroscope)
        {
            gyro = Input.gyro;
            gyro.enabled = true;
            useGyro = true;
        }

        ShowScanUI(true);
        StartScanning();
    }

    // ── 開始掃描 ────────────────────────────────────────────────
    public void StartScanning()
    {
        isConnected = false;
        ShowScanUI(true);
        SetStatus("Please scan  QR Code");

        // 選後鏡頭（通常索引 0 是前鏡頭，1 是後鏡頭，不同裝置不同）
        WebCamDevice[] devices = WebCamTexture.devices;
        if (devices.Length == 0)
        {
            SetStatus("Can't Find Camera！");
            return;
        }

        // 嘗試選後鏡頭
        string camName = devices[0].name;
        for (int i = 0; i < devices.Length; i++)
        {
            if (!devices[i].isFrontFacing)
            {
                camName = devices[i].name;
                break;
            }
        }

        camTexture = new WebCamTexture(camName, 1280, 720, 30);
        if (cameraFeed != null)
        {
            cameraFeed.texture = camTexture;
            // 修正 Android 相機旋轉
            cameraFeed.rectTransform.localEulerAngles =
                new Vector3(0, 0, -camTexture.videoRotationAngle);
        }

        camTexture.Play();
        isScanning = true;
        Debug.Log($"[掃描] 使用相機：{camName}");
    }

    // ── Update ──────────────────────────────────────────────────
    void Update()
    {
        // 掃描 QR Code
        if (isScanning)
        {
            scanTimer += Time.deltaTime;
            if (scanTimer >= scanInterval)
            {
                scanTimer = 0f;
                TryDecodeQR();
            }
        }

        // 傳送陀螺儀數據
        if (isConnected)
        {
            sendTimer += Time.deltaTime;
            if (sendTimer >= sendInterval)
            {
                sendTimer = 0f;
                SendGyroData();
            }
        }
    }

    // ── QR Code 解碼 ────────────────────────────────────────────
    void TryDecodeQR()
    {
        if (camTexture == null || !camTexture.isPlaying) return;
        if (camTexture.width < 100) return;

        try
        {
            IBarcodeReader reader = new BarcodeReader();

            var snap = new Texture2D(camTexture.width, camTexture.height, TextureFormat.ARGB32, false);
            snap.SetPixels32(camTexture.GetPixels32());

            var result = reader.Decode(
                snap.GetRawTextureData(),
                camTexture.width,
                camTexture.height,
                RGBLuminanceSource.BitmapFormat.ARGB32
            );

            Destroy(snap); // 避免記憶體洩漏

            if (result != null)
            {
                Debug.Log("[掃描] 識別到：" + result.Text);
                ParseQRContent(result.Text);
            }
        }
        catch (Exception e)
        {
            Debug.Log("[掃描] 等待中... " + e.Message);
        }
    }

    // 解析 QR Code 內容：GYRO:<IP>:<Port>
    void ParseQRContent(string text)
    {
        if (!text.StartsWith("GYRO:")) return;

        string[] parts = text.Substring(5).Split(':');
        if (parts.Length != 2) return;
        if (!int.TryParse(parts[1], out int port)) return;

        serverIP = parts[0];
        serverPort = port;

        // 停止掃描，開始傳送
        isScanning = false;
        isConnected = true;
        camTexture.Stop();

        ShowScanUI(false);
        SetStatus($"Connected to {serverIP}:{serverPort}\nshake phone to control the box！");
        Debug.Log($"[connect] {serverIP}:{serverPort}");
    }

    // ── 傳送陀螺儀數據 ──────────────────────────────────────────
    void SendGyroData()
    {
        try
        {
            Vector3 rotRate, acc;
            if (useGyro)
            {
                rotRate = gyro.rotationRate;
                acc = gyro.userAcceleration + gyro.gravity;
            }
            else
            {
                rotRate = Vector3.zero;
                acc = Input.acceleration;
            }

            string msg = string.Format(
                "gyro:{0:F4},{1:F4},{2:F4}|acc:{3:F4},{4:F4},{5:F4}",
                rotRate.x, rotRate.y, rotRate.z,
                acc.x, acc.y, acc.z
            );

            byte[] data = Encoding.UTF8.GetBytes(msg);
            var ep = new IPEndPoint(IPAddress.Parse(serverIP), serverPort);
            sendUdp.Send(data, data.Length, ep);
        }
        catch (Exception e)
        {
            Debug.LogWarning("[send] fail：" + e.Message);
            isConnected = false;
            ShowScanUI(true);
            SetStatus("disconnected，please scan again");
        }
    }

    // ── UI 切換 ─────────────────────────────────────────────────
    void ShowScanUI(bool show)
    {
        if (scanPanel != null) scanPanel.SetActive(show);
        if (connectedPanel != null) connectedPanel.SetActive(!show);
    }

    void SetStatus(string msg)
    {
        if (statusText != null) statusText.text = msg;
        if (scanHintText != null && isScanning) scanHintText.text = msg;
        Debug.Log("[status] " + msg);
    }

    public void Btn_ConnectClick() 
    {
        StartScanning();
    }

    void OnDestroy()
    {
        isScanning = false;
        camTexture?.Stop();
        sendUdp?.Close();
    }

    void OnApplicationPause(bool paused)
    {
        if (paused)
        {
            camTexture?.Stop();
        }
        else if (isScanning)
        {
            camTexture?.Play();
        }
    }
}