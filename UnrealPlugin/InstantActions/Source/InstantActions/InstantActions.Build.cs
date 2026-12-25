using UnrealBuildTool;

public class InstantActions : ModuleRules
{
	public InstantActions(ReadOnlyTargetRules Target) : base(Target)
	{
		PCHUsage = PCHUsageMode.UseExplicitOrSharedPCHs;

		PublicDependencyModuleNames.AddRange(new string[]
		{
			"Core",
			"CoreUObject",
			"Engine",
			"DeveloperSettings",
			"EditorSubsystem",
		});

		PrivateDependencyModuleNames.AddRange(new string[]
		{
			"UnrealEd",
			"Slate",
			"SlateCore",
			"Sockets",
			"Networking",
			"Json",
			"Settings",
			"LevelEditor",
			"Blutility",
			"UMG",
			"UMGEditor",
			"MainFrame",
			"AssetRegistry",
			"ContentBrowser",
		});

		if (Target.Platform == UnrealTargetPlatform.Win64)
		{
			// Live Coding compile state and patch notifications (haptics on the Logi side).
			PrivateDependencyModuleNames.Add("LiveCoding");
		}

		if (Target.Version.MajorVersion >= 5)
		{
			// UnrealWidgetFwd.h (gizmo modes) moved to EditorFramework in UE5.
			PrivateDependencyModuleNames.Add("EditorFramework");
		}
	}
}
