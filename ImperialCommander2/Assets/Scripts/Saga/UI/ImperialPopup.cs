using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Saga
{
	public class ImperialPopup : MonoBehaviour
	{
		public GameObject handItemPrefab, handBlocker;
		public Text titleText, closeButtonText, threatText;
		public TextMeshProUGUI threat, depMod, threatValue, depmodValue;
		public Toggle threatToggle, deployToggle;
		public Transform container;
		public PopupBase popupBase;
		public Button optionalDeploymentButton;
		public HelpPanel helpPanel;

		public void Show()
		{
			InputManager.Instance.PushFocus( gameObject );

			titleText.text = DataStore.uiLanguage.sagaMainApp.imperialMenu;
			threat.text = DataStore.uiLanguage.uiMainApp.debugThreatUC;
			threatValue.text = DataStore.sagaSessionData.gameVars.currentThreat.ToString();
			// P85 (T. ruling 27.12.): the deployment modifier does not exist
			// in tactical missions (no mode roll, hard 0) - showing a number
			// that never moves and never acts would only confuse the table.
			// The whole row (label + value) leaves the menu there; legacy
			// keeps it exactly as before.
			bool tac85row = TacticalAI.TacticalAIBridge.TacticalMissionActive();
			depMod.gameObject.SetActive( !tac85row );
			depmodValue.gameObject.SetActive( !tac85row );
			depMod.text = DataStore.uiLanguage.uiMainApp.debugDepModUC;
			depmodValue.text = DataStore.sagaSessionData.gameVars.deploymentModifier.ToString();
			closeButtonText.text = DataStore.uiLanguage.uiSetup.continueBtn;
			threatText.text = DataStore.uiLanguage.uiMainApp.modThreatHeading;

			optionalDeploymentButton.interactable = DataStore.gameType == GameType.Saga;

			//set toggle values
			handBlocker.SetActive( true );
			//toggle pause threat/deployment buttons
			threatToggle.gameObject.SetActive( false );
			deployToggle.gameObject.SetActive( false );
			threatToggle.isOn = DataStore.sagaSessionData.gameVars.pauseThreatIncrease;
			deployToggle.isOn = DataStore.sagaSessionData.gameVars.pauseDeployment;
			threatToggle.gameObject.SetActive( true );
			deployToggle.gameObject.SetActive( true );
			popupBase.Show( () =>
			{
				foreach ( var item in DataStore.deploymentHand )
				{
					var obj = Instantiate( handItemPrefab, container );
					obj.GetComponent<ImperialHandItem>().Init( item );
				}
			} );
		}

		public void Close()
		{
			popupBase.Close( () =>
			{
				foreach ( Transform item in container )
				{
					Destroy( item.gameObject );
				}
			} );
		}

		public void AddThreat()
		{
			DataStore.sagaSessionData.ModifyThreat( 1, true );
			threatValue.text = DataStore.sagaSessionData.gameVars.currentThreat.ToString();
		}

		public void RemoveThreat()
		{
			DataStore.sagaSessionData.ModifyThreat( -1, true );
			threatValue.text = DataStore.sagaSessionData.gameVars.currentThreat.ToString();
		}

		public void ToggleHandVisibility()
		{
			handBlocker.SetActive( !handBlocker.activeSelf );
		}

		public void OptionalDeployment()
		{
			if ( DataStore.gameType != GameType.Saga )
				return;

			Close();
			Debug.Log( "ImperialPopup::OptionalDeployment()::PROCESSING OptionalDeployment" );
			//M13c (T. 28.10): tactical campaign missions -> the AI places
			//(existing deterministic DP law) and the spot is MARKED + announced;
			//legacy missions -> the manual placement window for the DM. The
			//fork is the Core decision (OptionalDeploy.Path, pinned by the
			//harness fixture), delivered through the Bridge seam.
			bool manual = TacticalAI.TacticalAIBridge.OptionalDeployPath()
				== TacticalAI.Core.OptionalDeploy.PathManual;
			DeploymentGroupOverride ovrd = new DeploymentGroupOverride( "" );
			ovrd.deploymentPoint = DeploymentSpot.Active;
			ovrd.specificDeploymentPoint = System.Guid.Empty;
			ovrd.useThreat = true;
			ovrd.threatCost = 0;
			//M13f: buttonFlow=true is the explicit DM-button marker; the
			//predicate in SagaDeploymentPopup must never infer the flow
			//from ovrd (this call passes ovrd NON-null).
			FindObjectOfType<SagaController>().deploymentPopup.Show( DeployMode.Landing, true, true, null, ovrd, manual, buttonFlow: true );
		}

		public void OnHelpClick()
		{
			helpPanel.Show();
		}

		private void Update()
		{
			if ( InputManager.Instance.GetFocusedInput( gameObject, FocusedInputType.DismissDialog ) )
				Close();
		}
	}
}
