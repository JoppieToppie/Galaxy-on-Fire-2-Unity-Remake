import ghidra.app.script.GhidraScript;
import ghidra.app.decompiler.*;
import ghidra.program.model.listing.*;
import java.io.*;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.file.StandardCopyOption;
public class DecompAll extends GhidraScript {
  public void run() throws Exception {
    String outDir = getScriptArgs()[0];
    new File(outDir).mkdirs();
    DecompInterface d = new DecompInterface();
    try {
      DecompileOptions o = new DecompileOptions(); d.setOptions(o);
      if (!d.openProgram(currentProgram)) throw new IOException(d.getLastMessage());
      String digest = currentProgram.getExecutableSHA256();
      if (digest == null || !digest.matches("[a-fA-F0-9]{64}")) throw new IOException("Missing executable SHA256");
      digest = digest.toLowerCase(java.util.Locale.ROOT);
      Path root = Path.of(outDir);
      Path generation = Files.createTempDirectory(root, digest + "-");
      int n=0;
      try (BufferedWriter idx = new BufferedWriter(Files.newBufferedWriter(generation.resolve("_functions.tsv")));
           BufferedWriter out = new BufferedWriter(Files.newBufferedWriter(generation.resolve("_all.c")))) {
        for (Function f : currentProgram.getFunctionManager().getFunctions(true)) {
          if (f.isThunk() || f.isExternal()) continue;
          monitor.checkCancelled();
          String name = f.getName(true);
          long size = f.getBody().getNumAddresses();
          DecompileResults r = d.decompileFunction(f, 180, monitor);
          String c = (r != null && r.decompileCompleted()) ? r.getDecompiledFunction().getC() : "/* decompile failed: " + (r==null?"null":r.getErrorMessage()) + " */\n";
          out.write("//@@FUNC\t" + name + "\t" + f.getEntryPoint() + "\t" + size); out.newLine();
          out.write(c); out.newLine();
          idx.write(name + "\t" + f.getEntryPoint() + "\t" + size + "\t" + (r!=null && r.decompileCompleted())); idx.newLine();
          if (++n % 250 == 0) { println("done " + n); out.flush(); idx.flush(); }
        }
      }
      if (n == 0) throw new IOException("Empty dump");
      Path marker = Files.createTempFile(root, digest, ".tmp");
      Files.writeString(marker, generation.getFileName().toString());
      monitor.checkCancelled();
      Files.move(marker, root.resolve(digest + ".current"), StandardCopyOption.ATOMIC_MOVE, StandardCopyOption.REPLACE_EXISTING);
      println("TOTAL " + n);
    } finally { d.dispose(); }
  }
}
