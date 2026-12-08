using HarmonyLib;
using UnityEngine;

namespace Companions;

[HarmonyPatch(typeof(VisEquipment), "UpdateBaseModel")]
internal static class VisEquipment_UpdateBaseModel_Patch
{
	private static readonly int ModelIndexHash = "ModelIndex".GetStableHashCode();

	private static void Prefix(VisEquipment __instance)
	{
		if (!CompanionSetup.IsCompanionVisEquip(__instance) || __instance.m_models == null || __instance.m_models.Length == 0 || __instance.m_bodyModel == null)
		{
			return;
		}
		ZNetView component = __instance.GetComponent<ZNetView>();
		int num = 0;
		if (component?.GetZDO() != null)
		{
			num = component.GetZDO().GetInt(ModelIndexHash);
		}
		if (num < 0 || num >= __instance.m_models.Length)
		{
			return;
		}
		VisEquipment.PlayerModel playerModel = __instance.m_models[num];
		if (playerModel != null)
		{
			Mesh mesh = playerModel.m_mesh;
			if (!(mesh == null) && __instance.m_bodyModel.sharedMesh != null && __instance.m_bodyModel.sharedMesh != mesh)
			{
				__instance.m_bodyModel.sharedMesh = null;
			}
		}
	}
}

[HarmonyPatch(typeof(Humanoid), "SetupVisEquipment")]
internal static class Humanoid_SetupVisEquipment_SyncHands_Patch
{
	private static readonly AccessTools.FieldRef<VisEquipment, int> s_visLeftItem = AccessTools.FieldRefAccess<VisEquipment, int>("m_leftItem");

	private static readonly AccessTools.FieldRef<VisEquipment, int> s_visRightItem = AccessTools.FieldRefAccess<VisEquipment, int>("m_rightItem");

	private static readonly AccessTools.FieldRef<VisEquipment, int> s_visLeftVariant = AccessTools.FieldRefAccess<VisEquipment, int>("m_leftItemVariant");

	private static readonly AccessTools.FieldRef<VisEquipment, int> s_visLeftQuality = AccessTools.FieldRefAccess<VisEquipment, int>("m_leftItemQuality");

	private static readonly AccessTools.FieldRef<VisEquipment, int> s_visRightQuality = AccessTools.FieldRefAccess<VisEquipment, int>("m_rightItemQuality");

	private static void Postfix(Humanoid __instance, VisEquipment visEq, bool isRagdoll)
	{
		if (isRagdoll || __instance == null || visEq == null || !CompanionSetup.IsCompanionVisEquip(visEq))
		{
			return;
		}
		SyncHandVisuals(__instance, visEq);
	}

	internal static void SyncHandVisuals(Humanoid humanoid, VisEquipment visEq)
	{
		if (humanoid == null || visEq == null)
		{
			return;
		}
		ZNetView nview = humanoid.GetComponent<ZNetView>();
		if (nview == null || !nview.IsValid() || !nview.IsOwner())
		{
			return;
		}
		ZDO zdo = nview.GetZDO();
		if (zdo == null)
		{
			return;
		}
		ItemDrop.ItemData left = ReflectionHelper.GetLeftItem(humanoid);
		ItemDrop.ItemData right = ReflectionHelper.GetRightItem(humanoid);

		int leftHash = (left?.m_dropPrefab != null) ? left.m_dropPrefab.name.GetStableHashCode() : 0;
		int leftVariant = (left != null) ? left.m_variant : 0;
		int leftQuality = (left != null) ? left.m_quality : 0;

		int rightHash = (right?.m_dropPrefab != null) ? right.m_dropPrefab.name.GetStableHashCode() : 0;
		int rightQuality = (right != null) ? right.m_quality : 0;

		// VisEquipment inicializa m_leftItem/m_rightItem en 0 al recargar un ZDO existente.
		// Si el ZDO tenía un arco en s_leftItem y al recargar equipa un arma a dos manos en
		// s_rightItem, SetLeftItem(0) no escribe en el ZDO porque el caché ya es 0, dejando
		// visibles ambas armas (una en cada mano). Aquí se fuerza la coherencia con el Humanoid.
		if (zdo.GetInt(ZDOVars.s_leftItem) != leftHash || zdo.GetInt(ZDOVars.s_leftItemVariant) != leftVariant || zdo.GetInt(ZDOVars.s_leftItemQuality) != leftQuality)
		{
			zdo.Set(ZDOVars.s_leftItem, leftHash);
			zdo.Set(ZDOVars.s_leftItemVariant, leftVariant);
			zdo.Set(ZDOVars.s_leftItemQuality, leftQuality);
		}
		s_visLeftItem(visEq) = leftHash;
		s_visLeftVariant(visEq) = leftVariant;
		s_visLeftQuality(visEq) = leftQuality;

		if (zdo.GetInt(ZDOVars.s_rightItem) != rightHash || zdo.GetInt(ZDOVars.s_rightItemQuality) != rightQuality)
		{
			zdo.Set(ZDOVars.s_rightItem, rightHash);
			zdo.Set(ZDOVars.s_rightItemQuality, rightQuality);
		}
		s_visRightItem(visEq) = rightHash;
		s_visRightQuality(visEq) = rightQuality;
	}
}
