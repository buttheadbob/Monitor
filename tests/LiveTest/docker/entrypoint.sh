#!/usr/bin/env bash
# Copies the repository, builds Monitor's Quasar plugin and its Magnetar companion, then starts Quasar.
# Monitor's Magnetar plugin is compiled from source by Magnetar itself when the server starts, from /plugins/Monitor.
set -euo pipefail

DS=/data/ManagedRuntime/Tools/SpaceEngineersDedicatedServer

rm -rf /plugins/Monitor
mkdir -p /plugins/Monitor
tar -C /src \
    --exclude=.git --exclude=.claude --exclude=bin --exclude=obj --exclude=GameBinaries --exclude=TorchBinaries \
    --exclude=node_modules --exclude=artifacts --exclude='*.png' --exclude=BenchmarkDotNet.Artifacts \
    -cf - . | tar -C /plugins/Monitor -xf -

cd /plugins/Monitor

dotnet build src/SenX.Monitor.Quasar/SenX.Monitor.Quasar.csproj -c Release -v:minimal \
    -p:QuasarPluginAbstractionsAssembly=/opt/quasar/Quasar.Plugin.Abstractions.dll \
    -p:QuasarUiAbstractionsAssembly=/opt/quasar/Quasar.Ui.Abstractions.dll

dotnet build src/SenX.Monitor.QuasarCompanion/SenX.Monitor.QuasarCompanion.csproj -c Release -v:minimal \
    -o .quasar/companions/senx.monitor -p:Platform=x64 -p:CopyLocalLockFileAssemblies=true \
    -p:MagnetarProtocolAssembly=/opt/quasar/Agent/Magnetar.Protocol.dll -p:DS64="$DS/DedicatedServer64" -p:Magnetar=/magnetar

echo MONITORLIVE_BUILD_OK

cd /opt/quasar
exec /opt/quasar/Quasar
