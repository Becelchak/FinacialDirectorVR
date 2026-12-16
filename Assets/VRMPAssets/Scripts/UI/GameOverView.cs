using UnityEngine;
using TMPro;
using System.Text;

namespace XRMultiplayer
{
    /// <summary>
    /// Local results window shown to every client when
    /// <see cref="GameEndManager"/> reports game over. Displays the winner
    /// (or draw) and a final-statistics line per player: capital, production
    /// level and resources. The panel stays hidden until the game ends.
    /// Purely local UI — reads replicated NetworkVariables, no networking.
    /// </summary>
    public class GameOverView : MonoBehaviour
    {
        [Header("References (auto-found by name when empty)")]
        [SerializeField] GameObject m_Panel;
        [SerializeField] TMP_Text m_TitleLabel;
        [SerializeField] TMP_Text m_WinnerLabel;
        [SerializeField] TMP_Text m_StatsLabel;

        GameEndManager m_Manager;

        void OnEnable()
        {
            m_Manager = GameEndManager.Instance;
            if (m_Manager == null)
                return;
            m_Manager.OnGameOverChanged += Refresh;
            Refresh();
        }

        void OnDisable()
        {
            if (m_Manager != null)
                m_Manager.OnGameOverChanged -= Refresh;
        }

        void Update()
        {
            // Manager may spawn after this panel.
            if (m_Manager == null)
            {
                m_Manager = GameEndManager.Instance;
                if (m_Manager != null)
                {
                    m_Manager.OnGameOverChanged += Refresh;
                    Refresh();
                }
            }
        }

        void Refresh()
        {
            if (m_Manager == null || !m_Manager.GameOver)
                return;

            if (m_Panel == null)
                m_Panel = gameObject;
            m_Panel.SetActive(true);

            var tm = TurnManager.Instance;
            long winner = m_Manager.WinnerClientId;

            if (m_TitleLabel != null)
                m_TitleLabel.text = "ИГРА ОКОНЧЕНА";

            if (m_WinnerLabel != null)
            {
                if (winner == GameEndManager.DrawResult)
                    m_WinnerLabel.text = "Ничья — равный капитал";
                else
                {
                    string name = tm != null ? tm.GetPlayerName((ulong)winner) : $"Player {winner}";
                    m_WinnerLabel.text = $"Победитель: {name}";
                }
            }

            if (m_StatsLabel != null)
                m_StatsLabel.text = BuildStats();
        }

        string BuildStats()
        {
            var sb = new StringBuilder();
            sb.AppendLine("Итоговая статистика:");
            sb.AppendLine();

            var states = m_Manager.GetPlayerStates();
            ulong localId = XRINetworkGameManager.LocalId;
            var tm = TurnManager.Instance;

            foreach (var ps in states)
            {
                string name = tm != null ? tm.GetPlayerName(ps.OwnerClientId) : $"Player {ps.OwnerClientId}";
                string you = ps.OwnerClientId == localId ? "  <— вы" : "";
                sb.AppendLine($"{name}{you}");
                sb.AppendLine($"  {PlayerState.GetTypeName(ps.EnterpriseType)}, " +
                              $"уровень {ps.TrackLevel}/{PlayerState.MaxProductionLevel}");
                sb.AppendLine($"  Капитал: {ps.Money} у.е.");

                var res = new StringBuilder("  Ресурсы:");
                for (int i = 0; i < PlayerState.ResourceCount; i++)
                    res.Append($" {PlayerState.GetTypeName((PlayerState.ResourceType)i)}:{ps.GetResourceAmount((PlayerState.ResourceType)i)}");
                sb.AppendLine(res.ToString());
                sb.AppendLine();
            }
            return sb.ToString();
        }
    }
}
