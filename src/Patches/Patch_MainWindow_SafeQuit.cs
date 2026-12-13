using System;
using System.Reflection;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Waylith;

namespace SharpIce.RimWorldMod.ImprovedWindowQuit.Patches;

[HarmonyPatch]
public static class MainWindowHandler_OnCloseRequested_SafeQuit
{
	/// <summary>
	/// 是否存在正在处理的退出请求
	/// </summary>
	private static bool pendingCloseConfirm;

	[HarmonyTargetMethod]
	public static MethodBase? TargetMethod()
	{
		var handlerType = typeof(EngineApplication).Assembly.GetType(
			"Waylith.Input.MainWindowHandler",
			throwOnError: false
		);
		if (handlerType == null)
		{
			Log.Error("Could not find type 'Waylith.Input.MainWindowHandler'.");
			return null;
		}

		var method = handlerType.GetMethod(
			"Waylith.Windowing.IWindowHandler.OnCloseRequested",
			BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly
		);
		if (method == null)
		{
			Log.Error("Could not find method 'Waylith.Windowing.IWindowHandler.OnCloseRequested'.");
		}

		return method;
	}

	[HarmonyPrefix]
	public static bool Prefix(ref bool __result)
	{
		__result = false;

		// 防止多次点击，如果已经有了还在处理的退出请求则当前直接认为不退出游戏
		if (pendingCloseConfirm)
		{
			return false;
		}

		// 游戏未彻底加载完成时提供快速退出
		if (!PlayDataLoader.Loaded || LongEventHandler.AnyEventNowOrWaiting)
		{
			Application.Quit(0);
			return false;
		}

		pendingCloseConfirm = true;
		HandleCloseRequest();

		return false;
	}

	private static void HandleCloseRequest()
	{
		// 处于游戏存档中
		if (Current.ProgramState == ProgramState.Playing && Current.Game != null)
		{
			// 游戏内特殊操作
			if (GameDataSaveLoader.SavingIsTemporarilyDisabled)
			{
				Find.WindowStack.Add(
					Dialog_MessageBox.CreateConfirmation(
						"SharpIce.ImprovedWindowQuit.ConfirmQuitSavingDisabled".Translate(),
						title: null,
						destructive: true,
						layer: WindowLayer.Super,
						confirmedAct: Root.Shutdown,
						cancelAct: () =>
						{
							pendingCloseConfirm = false;
						}
					)
				);
				return;
			}

			// 硬核模式
			var gameInfo = Current.Game.Info;
			if (gameInfo.permadeathMode)
			{
				LongEventHandler.QueueLongEvent(
					action: SaveAndQuitPermadeath,
					textKey: "SavingLongEvent",
					showExtraUIInfo: false,
					exceptionHandler: null,
					doAsynchronously: false
				);
				return;
			}

			// 普通模式且有未保存的进度
			if (GameDataSaveLoader.CurrentGameStateIsValuable)
			{
				Find.WindowStack.Add(
					Dialog_MessageBox.CreateConfirmation(
						text: "ConfirmQuit".Translate(),
						title: null,
						destructive: true,
						layer: WindowLayer.Super,
						confirmedAct: Root.Shutdown,
						cancelAct: () =>
						{
							pendingCloseConfirm = false;
						}
					)
				);
				return;
			}
		}

		// 兜底
		Find.WindowStack.Add(
			Dialog_MessageBox.CreateConfirmation(
				text: "SharpIce.ImprovedWindowQuit.ConfirmQuitGeneral".Translate(),
				title: null,
				destructive: true,
				layer: WindowLayer.Super,
				confirmedAct: Root.Shutdown,
				cancelAct: () =>
				{
					pendingCloseConfirm = false;
				}
			)
		);
	}

	/// <summary>
	/// 在硬核模式下保存当前存档并在完成后关闭游戏。
	/// 若保存失败，会重置退出确认状态、记录错误日志并提示玩家取消退出。
	/// </summary>
	private static void SaveAndQuitPermadeath()
	{
		var gameInfo = Current.Game?.Info;
		if (gameInfo == null || string.IsNullOrEmpty(gameInfo.permadeathModeUniqueName))
		{
			pendingCloseConfirm = false;

			Log.Error("Permadeath save failed: unable to obtain a valid save name.");

			LongEventHandler.ExecuteWhenFinished(() =>
			{
				Messages.Message(
					"SharpIce.ImprovedWindowQuit.PermadeathSaveInvalidName".Translate(),
					MessageTypeDefOf.RejectInput,
					historical: false
				);
			});
			return;
		}

		try
		{
			GameDataSaveLoader.SaveGame(gameInfo.permadeathModeUniqueName);
		}
		catch (Exception e)
		{
			pendingCloseConfirm = false;

			Log.Error(e.ToString());

			LongEventHandler.ExecuteWhenFinished(() =>
			{
				Messages.Message(
					"SharpIce.ImprovedWindowQuit.PermadeathSaveFailed".Translate(),
					MessageTypeDefOf.RejectInput,
					historical: false
				);
			});

			return;
		}

		LongEventHandler.ExecuteWhenFinished(Root.Shutdown);
	}
}
