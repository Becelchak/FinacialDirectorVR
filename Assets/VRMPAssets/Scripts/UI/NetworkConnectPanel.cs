using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.UI;

namespace XRMultiplayer
{
    /// <summary>
    /// World-space panel that lets players host or join a LocalOnly session
    /// without opening the hand menu. Place in front of the XR Origin spawn.
    /// </summary>
    public class NetworkConnectPanel : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] TMP_Text m_StatusText;
        [SerializeField] TMP_InputField m_IpInput;
        [SerializeField] GameObject m_ConnectGroup;
        [SerializeField] Button m_HostButton;
        [SerializeField] Button m_JoinButton;
        [SerializeField] Button m_DisconnectButton;

        void Awake()
        {
            if (m_HostButton != null)
                m_HostButton.onClick.AddListener(OnHost);
            if (m_JoinButton != null)
                m_JoinButton.onClick.AddListener(OnJoin);
            if (m_DisconnectButton != null)
                m_DisconnectButton.onClick.AddListener(OnDisconnect);
        }

        void OnEnable()
        {
            XRINetworkGameManager.CurrentConnectionState.Subscribe(OnStateChanged);
            XRINetworkGameManager.Connected.Subscribe(OnConnectedChanged);
            Refresh();
        }

        void OnDisable()
        {
            XRINetworkGameManager.CurrentConnectionState.Unsubscribe(OnStateChanged);
            XRINetworkGameManager.Connected.Unsubscribe(OnConnectedChanged);
        }

        void OnStateChanged(XRINetworkGameManager.ConnectionState state) => Refresh();
        void OnConnectedChanged(bool connected) => Refresh();

        void Refresh()
        {
            var state = XRINetworkGameManager.CurrentConnectionState.Value;
            bool connected = XRINetworkGameManager.Connected.Value;

            if (m_StatusText != null)
            {
                m_StatusText.text = connected
                    ? $"Connected: {XRINetworkGameManager.ConnectedRoomName.Value}"
                    : $"State: {state}";
            }

            bool canConnect = state == XRINetworkGameManager.ConnectionState.Authenticated && !connected;
            if (m_ConnectGroup != null)
                m_ConnectGroup.SetActive(canConnect);
            if (m_DisconnectButton != null)
                m_DisconnectButton.gameObject.SetActive(connected);
        }

        void SetStatus(string text)
        {
            if (m_StatusText != null)
                m_StatusText.text = text;
        }

        void OnHost()
        {
            if (XRINetworkGameManager.Instance == null) return;
            SetStatus("Hosting...");
            XRINetworkGameManager.Instance.HostLocalConnection();
        }

        void OnJoin()
        {
            if (XRINetworkGameManager.Instance == null) return;

            string ip = m_IpInput != null ? m_IpInput.text.Trim() : string.Empty;
            if (string.IsNullOrEmpty(ip))
            {
                SetStatus("Enter host IP address");
                return;
            }

            var transport = NetworkManager.Singleton != null
                ? NetworkManager.Singleton.NetworkConfig.NetworkTransport as UnityTransport
                : null;
            if (transport != null)
                transport.ConnectionData.Address = ip;

            SetStatus($"Joining {ip}...");
            XRINetworkGameManager.Instance.JoinLocalConnection();
        }

        void OnDisconnect()
        {
            if (XRINetworkGameManager.Instance == null) return;
            SetStatus("Disconnecting...");
            XRINetworkGameManager.Instance.Disconnect();
        }
    }
}
