// Throwaway: runs SpikeExports.RunTurns in a worker and posts the result.
import { dotnet } from './_framework/dotnet.js';

const { getAssemblyExports, getConfig } = await dotnet.create();
const exports = (await getAssemblyExports(getConfig().mainAssemblyName)).Delve.Web.SpikeExports;
self.onmessage = ({ data }) => self.postMessage(exports.RunTurns(data.monsters, data.turns));
self.postMessage('ready');
