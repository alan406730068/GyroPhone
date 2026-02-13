using UnityEngine;
using UnityEngine.UI;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

public class GyroSender : MonoBehaviour
{
    [Header("UI")]
    public Text statusText;

    [Header("設定")]
    public float sendRate = 60f;

    private UdpClient udpClient;
    private UdpClient broadcastClient;
    private Gyroscope gyro;
    private Thread discoveryThread;

    private bool isConnected = false;
    private bool gyroEnabled = false;
    private string serverIP = "";
    private int serverPort = 8888;
    private int broadcastPort = 8889;
    private float sendTimer = 0f;

    void Start()
    {
        // 啟用陀螺儀
        if (SystemInfo.supportsGyroscope)
        {
            gyro = Input.gyro;
            gyro.enabled = true;
            gyroEnabled = true;
            UpdateStatus("陀螺儀已啟用\n\n正在尋找電腦...");
        }
        else
        {
            UpdateStatus("錯誤:不支援陀螺儀!");
            return;
        }

        // 開始自動發現
        StartDiscovery();
    }

    void StartDiscovery()
    {
        discoveryThread = new Thread(new ThreadStart(DiscoverServer));
        discoveryThread.IsBackground = true;
        discoveryThread.Start();
    }

    void DiscoverServer()
    {
        try
        {
            broadcastClient = new UdpClient();
            broadcastClient.EnableBroadcast = true;

            while (!isConnected)
            {
                // 發送廣播尋找電腦
                string message = "GYRO_DISCOVER";
                byte[] data = Encoding.UTF8.GetBytes(message);
                IPEndPoint broadcastEndpoint = new IPEndPoint(IPAddress.Broadcast, broadcastPort);
                broadcastClient.Send(data, data.Length, broadcastEndpoint);

                Debug.Log("發送廣播尋找電腦...");

                // 等待回應
                broadcastClient.Client.ReceiveTimeout = 1000;

                try
                {
                    IPEndPoint remoteEndPoint = new IPEndPoint(IPAddress.Any, 0);
                    byte[] receiveData = broadcastClient.Receive(ref remoteEndPoint);
                    string response = Encoding.UTF8.GetString(receiveData);

                    if (response.StartsWith("GYRO_SERVER"))
                    {
                        serverIP = remoteEndPoint.Address.ToString();
                        ConnectToServer();
                        break;
                    }
                }
                catch (SocketException)
                {
                    // 超時,繼續嘗試
                }

                Thread.Sleep(1000); // 每秒嘗試一次
            }
        }
        catch (System.Exception e)
        {
            Debug.LogError($"發現失敗: {e.Message}");
        }
    }

    void ConnectToServer()
    {
        try
        {
            udpClient = new UdpClient();
            isConnected = true;

            Debug.Log($"已發現電腦: {serverIP}");

            // 在主線程更新UI
            UpdateStatus($"✓ 已自動連接!\n{serverIP}:{serverPort}\n\n開始傳送陀螺儀數據...");

#if UNITY_ANDROID || UNITY_IOS
            Handheld.Vibrate(); // 震動提示連接成功
#endif
        }
        catch (System.Exception e)
        {
            Debug.LogError($"連接失敗: {e.Message}");
            isConnected = false;
        }
    }

    void Update()
    {
        if (!isConnected || !gyroEnabled) return;

        sendTimer += Time.deltaTime;

        if (sendTimer >= 1f / sendRate)
        {
            sendTimer = 0f;
            SendGyroData();
        }
    }

    void SendGyroData()
    {
        try
        {
            Vector3 gravity = gyro.gravity;

            // 死區處理
            if (Mathf.Abs(gravity.x) < 0.1f) gravity.x = 0;
            if (Mathf.Abs(gravity.y) < 0.1f) gravity.y = 0;

            string data = $"{gravity.x:F4},{gravity.y:F4},{gravity.z:F4}";
            byte[] sendBytes = Encoding.UTF8.GetBytes(data);
            udpClient.Send(sendBytes, sendBytes.Length, serverIP, serverPort);

            // 更新UI
            UpdateStatus($"✓ 已連接: {serverIP}\n\n" +
                        $"陀螺儀:\n" +
                        $"X: {gravity.x:F2}\n" +
                        $"Y: {gravity.y:F2}\n" +
                        $"Z: {gravity.z:F2}");
        }
        catch (System.Exception e)
        {
            Debug.LogError($"發送錯誤: {e.Message}");
            isConnected = false;
        }
    }

    void UpdateStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }
    }

    void OnApplicationQuit()
    {
        isConnected = false;

        if (discoveryThread != null && discoveryThread.IsAlive)
        {
            discoveryThread.Abort();
        }

        if (udpClient != null) udpClient.Close();
        if (broadcastClient != null) broadcastClient.Close();
    }
}