#include "InstantActionsLog.h"
#include "Modules/ModuleManager.h"

DEFINE_LOG_CATEGORY(LogInstantActions);

// All logic lives in UInstantActionsSubsystem (an editor subsystem, created automatically).
IMPLEMENT_MODULE(FDefaultModuleImpl, InstantActions)
