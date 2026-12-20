// One worker per explicit Run. Each run gets a fresh runtime, heap and assembly namespace.
import { dotnet } from './_framework/dotnet.js';
self.onmessage = async event => {
  try {
    const runtime = await dotnet.create();
    const assembly = await runtime.getAssemblyExports('CodeLab.dll');
    self.postMessage(JSON.parse(assembly.CodeLab.Render(...event.data)));
  } catch (error) {
    self.postMessage({error:String(error)});
  }
};
