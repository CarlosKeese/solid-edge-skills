using System.Reflection;
using System.Collections.Generic;
using System.Runtime.InteropServices;

static class P
{
    [DllImport("oleaut32.dll", PreserveSig = false)] static extern void GetActiveObject(ref Guid rclsid, IntPtr r, [MarshalAs(UnmanagedType.IUnknown)] out object ppunk);
    static object Active(string progId) { var g = Type.GetTypeFromProgID(progId).GUID; GetActiveObject(ref g, IntPtr.Zero, out var o); return o; }

    // método com último parâmetro "[in] IDispatch*" que na prática é saída
    static object OutDisp(object target, string name, params object[] ins)
    {
        var args = ins.Concat(new object[] { new DispatchWrapper(null) }).ToArray();
        var mod = new ParameterModifier(args.Length); mod[args.Length - 1] = true;
        target.GetType().InvokeMember(name, BindingFlags.InvokeMethod, null, target, args, new[] { mod }, null, null);
        return args[^1];
    }

    // a = [mode, T, F, A(graus quadril), L(graus joelho), sinais...]
    static string SetMotion(dynamic j, string[] a)
    {
        string I = j.partI.name, J = j.partJ.name;
        bool hip = J.StartsWith("Aranha_Corpo");
        string leg = (hip ? I : J); int n = int.Parse(leg.Substring(leg.LastIndexOf(':') + 1));
        bool groupA = n == 1 || n == 3 || n == 6 || n == 8;
        bool left = n <= 4;
        string ph = groupA ? "0" : "3.14159"; var ci = System.Globalization.CultureInfo.InvariantCulture;
        double A = a.Length > 3 ? double.Parse(a[3]) : 12, L = a.Length > 4 ? double.Parse(a[4]) : 20;
        double sH = a.Length > 5 ? double.Parse(a[5]) : 1, sK = a.Length > 6 ? double.Parse(a[6]) : 1;
        dynamic oi = j.OrientationI; double kz = oi.K, ky = oi.J, kx = oi.I;
        string expr;
        if (hip)
        {
            double s = sH * (left ? 1 : -1) * Math.Sign(kz == 0 ? 1 : kz);
            expr = string.Format(ci, "{0:F4}*SIN(6.28319*TIME+{1})*STEP(TIME,0,0,0.5,1)", s * A * Math.PI / 180, ph);
        }
        else
        {
            // eixo do joelho é horizontal: o sinal do levantamento depende de para onde ele aponta
            double s = sK * (left ? 1 : -1);
            expr = Environment.GetEnvironmentVariable("JOELHO") == "step"
                ? string.Format(ci, "{0:F4}*STEP(COS(6.28319*TIME+{1}),0,0,0.5,1)*STEP(TIME,0,0,0.5,1)", s * L * Math.PI / 180, ph)
                : string.Format(ci, "{0:F4}*(1+COS(6.28319*TIME+{1}))*(1+COS(6.28319*TIME+{1}))*STEP(TIME,0,0,0.5,1)", s * L / 4 * Math.PI / 180, ph);
        }
        dynamic mz = j.Motions.RotateZ;
        mz.MotionType = 3;
        dynamic f = mz.Function;
        f.SetExpression(expr);
        return expr;
    }

    static int Chao()
    {
        dynamic app = Active("SolidEdge.Application");
        dynamic asm = null;
        for (int i = app.Documents.Count; i >= 1; i--)
        {
            dynamic d = app.Documents.Item(i);
            string nm = d.Name, fn = d.FullName;
            if (nm == "Aranha.asm") asm = d;
            // NUNCA fechar documento que este programa não criou: um doc sem arquivo pode ser
            // trabalho não salvo do usuário (antes este laço o fechava sem salvar).
            else if (string.IsNullOrEmpty(fn) || !System.IO.File.Exists(fn)) Console.WriteLine("aviso: documento não salvo aberto, deixado como está: " + nm);
        }
        if (asm == null) { Console.Error.WriteLine("Aranha.asm não está aberta no Solid Edge."); return 1; }
        string dir = System.IO.Path.GetDirectoryName((string)asm.FullName);
        string file = System.IO.Path.Combine(dir, "Aranha_Chao.par");
        if (!System.IO.File.Exists(file))
        {
            dynamic part = app.Documents.Add("SolidEdge.PartDocument");
            part.ModelingMode = 2; // documento criado por este codigo
            dynamic ps = part.ProfileSets.Add();
            dynamic prof = ps.Profiles.Add(part.RefPlanes.Item(1));
            double x = 0.200, y = 0.150;
            dynamic L = prof.Lines2d;
            L.AddBy2Points(-x, -y, x, -y); L.AddBy2Points(x, -y, x, y); L.AddBy2Points(x, y, -x, y); L.AddBy2Points(-x, y, -x, -y);
            for (int i = 1; i <= 4; i++) prof.Relations2d.AddKeypoint(L.Item(i), 1, L.Item(i % 4 + 1), 0);
            int st = prof.End(1); Console.WriteLine("End=" + st);
            dynamic models = part.Models;
            // array tipado de Profile: resolve a interop instalada
            var interop = System.Reflection.Assembly.LoadFrom(@"C:\Program Files\Siemens\Solid Edge 2026\Program\interop.SolidEdgePartLib.dll");
            var tProf = interop.GetType("SolidEdge.Part.Interop.Profile");
            var typed = Array.CreateInstance(tProf, 1); typed.SetValue(prof, 0);
            models.AddFiniteExtrudedProtrusion(1, typed, 2, 0.005);
            double[] mn = new double[3], mx = new double[3]; object omn = mn, omx = mx;
            dynamic body = models.Item(1).Body;
            body.GetRange(ref omn, ref omx); mn = (double[])omn; mx = (double[])omx;
            Console.WriteLine($"chao z {mn[2]*1000:F2}..{mx[2]*1000:F2} x {mn[0]*1000:F1}..{mx[0]*1000:F1}");
            part.SaveAs(file); part.Close(false);
            asm.Activate();
        }
        dynamic occ = asm.Occurrences.AddByFilename(file);
        // topo do chao em z = -29.9 mm (ponta da tibia: 16 - 50*sin60 - 2.5 = -29.8)
        Console.WriteLine("ocorrencia " + occ.Name);
        System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "chao_occ.txt"), (string)occ.Name);
        return 0;
    }

    static dynamic Asm() => ((dynamic)Active("Ddmseapi.DDMSEAddin")).ActiveAssembly;
    static dynamic AsmDoc()
    {
        dynamic app = Active("SolidEdge.Application");
        for (int i = 1; i <= app.Documents.Count; i++) { dynamic d = app.Documents.Item(i); if ((string)d.Name == "Aranha.asm") return d; }
        return null;
    }
    static dynamic Part(dynamic m, dynamic doc, string occName) => OutDisp(m, "GetPartBySource", doc.Occurrences.Item(occName));

    static int Info()
    {
        dynamic asm = Asm();
        Console.WriteLine("mecanismos: " + string.Join(" | ", (string[])asm.MechanismNames) + "  ativo: " + asm.ActiveMechanism);
        dynamic m = asm.Mechanism;
        dynamic g = m.Gravity;
        double gx = 0, gy = 0, gz = 0; g.GetVector(ref gx, ref gy, ref gz);
        Console.WriteLine($"gravidade on={g.Enabled} acc={g.Acceleration} vetor=({gx},{gy},{gz})  forca unid={m.ForceUnits} tempo={m.TimeUnits}");
        dynamic doc = AsmDoc();
        foreach (string n in new[] { "Aranha_Corpo.par:1", "Aranha_Femur.par:1", "Aranha_Tibia.par:1", "Aranha_Chao.par:1" })
        {
            try { dynamic p = Part(m, doc, n); Console.WriteLine($"{n}: {(p == null ? "null" : $"[{p.name}] motion={p.MotionType} dens={p.Density} densSrc={p.DensitySource} mat={p.MaterialID}")}"); }
            catch (Exception e) { Console.WriteLine($"{n}: erro {e.Message}"); }
        }
        dynamic parts = OutDisp(m, "GetElementsOfType", 1);
        Console.WriteLine("pecas: " + parts.Count);
        for (int k = 1; k <= parts.Count; k++) { dynamic p = OutDisp(parts, "Item", k); Console.WriteLine($"  {k} [{p.name}] motion={p.MotionType} dens={p.Density} src={p.SourceObject?.Name}"); }
        dynamic it = m.Integrator;
        Console.WriteLine($"integrador tipo={it.type} minStep={it.MinimumTimeStep} maxStep={it.MaximumTimeStep} maxIt={it.MaximumIterations} err={it.Error}");
        return 0;
    }

    static Dictionary<string, dynamic> Parts(dynamic m)
    {
        var d = new Dictionary<string, dynamic>();
        dynamic parts = OutDisp(m, "GetElementsOfType", 1);
        for (int k = 1; k <= parts.Count; k++) { dynamic p = OutDisp(parts, "Item", k); d[(string)p.name] = p; }
        return d;
    }

    // fisica <etapa> : prep | sim T F
    static int Fisica(string[] a)
    {
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        dynamic asm = Asm();
        string step = a.Length > 1 ? a[1] : "prep";
        if (step == "prep")
        {
            // nada de Create/Delete/Activate pela API (crash ao reentrar no ambiente): usa o mecanismo ATIVO
            dynamic m = asm.Mechanism;
            Console.WriteLine("ativo: " + asm.ActiveMechanism + " | todos: " + string.Join(" | ", (string[])asm.MechanismNames));
            dynamic joints = m.Joints;
            Console.WriteLine("juntas: " + joints.Count);
            for (int k = 1; k <= joints.Count; k++) { dynamic j = OutDisp(joints, "Item", k); Console.WriteLine($"  {k} [{j.partI.name}]-[{j.partJ.name}] -> " + SetMotion(j, new[] { "", "", "", "12", "20", "-1", "1" })); }
            var P = Parts(m);
            Console.WriteLine("pecas no mecanismo: " + P.Count + (P.ContainsKey("Aranha_Chao.par:1") ? " (com chao)" : " (SEM chao)"));
            P["Aranha_Corpo.par:1"].MotionType = 2;
            if (P.ContainsKey("Aranha_Chao.par:1")) P["Aranha_Chao.par:1"].MotionType = 3;
            Console.WriteLine($"corpo motion={P["Aranha_Corpo.par:1"].MotionType}");
            dynamic c = OutDisp(m, "AddContact3D", "Pes no chao");
            foreach (var kv in P) if (kv.Key.StartsWith("Aranha_Tibia")) c.AddPartSource(1, kv.Value);
            c.AddPartSource(2, P["Aranha_Chao.par:1"]);
            dynamic cp = c.ContactProperties;
            Console.WriteLine($"contato: 2 conjuntos={c.TwoPartSets} valid={c.Valid} | rest={cp.CoefficientOfRestitution} useRest={cp.UseCoefficientOfRestitution} k={cp.Stiffness} exp={cp.Exponent} damp={cp.Damping} pen={cp.Penetration} muS={cp.StaticFrictionCoefficient} muD={cp.DynamicFrictionCoefficient} vS={cp.StaticFrictionVelocity} vD={cp.DynamicFrictionVelocity} src={cp.source}");
            cp.StaticFrictionCoefficient = 0.9; cp.DynamicFrictionCoefficient = 0.7;
            Console.WriteLine($"atrito agora muS={cp.StaticFrictionCoefficient} muD={cp.DynamicFrictionCoefficient}");
            return 0;
        }
        if (step == "motores")
        {   // fisica motores <A> <L> : reescreve as 16 expressoes no mecanismo ativo
            dynamic m = asm.Mechanism; dynamic joints = m.Joints;
            for (int k = 1; k <= joints.Count; k++) { dynamic j = OutDisp(joints, "Item", k); string e = SetMotion(j, new[] { "", "", "", a[2], a[3], "-1", "1" }); if (k <= 2) Console.WriteLine($"  {k} [{j.partI.name}] -> {e}"); }
            Console.WriteLine("ok " + joints.Count + " juntas");
            return 0;
        }
        if (step == "fixachao") { var P = Parts(asm.Mechanism); P["Aranha_Chao.par:1"].MotionType = 3; Console.WriteLine($"[{asm.ActiveMechanism}] chao={P["Aranha_Chao.par:1"].MotionType} corpo={P["Aranha_Corpo.par:1"].MotionType}"); return 0; }
        if (step == "ativar") { asm.ActivateMechanism(a[2]); Console.WriteLine("ativo agora: " + asm.ActiveMechanism); return 0; }
        if (step == "pares")
        {   // fisica pares [muS] : lista os pares de contato e, com muS, ajusta todos
            dynamic m = asm.Mechanism; dynamic all = m.Elements; int n = 0;
            for (int k = 1; k <= all.Count; k++)
            {
                dynamic e = OutDisp(all, "Item", k); if ((int)e.type != 13) continue; n++;
                dynamic cp = e.ContactProperties;
                if (a.Length > 2) { double mu = double.Parse(a[2], ci); cp.source = 0; cp.StaticFrictionCoefficient = mu; cp.DynamicFrictionCoefficient = mu * 0.8; cp.StaticFrictionVelocity = 0.1; cp.DynamicFrictionVelocity = 1; }
                if (n <= 3 || ((string)e.partI.name).Contains("Chao") || ((string)e.partJ.name).Contains("Chao"))
                    Console.WriteLine($" [{e.name}] {e.partI.name}-{e.partJ.name} sup={e.Suppressed} src={cp.source} k={cp.Stiffness} muS={cp.StaticFrictionCoefficient} muD={cp.DynamicFrictionCoefficient} vS={cp.StaticFrictionVelocity} vD={cp.DynamicFrictionVelocity}");
            }
            Console.WriteLine("pares: " + n); return 0;
        }
        if (step == "supr")
        {   dynamic m = asm.Mechanism; dynamic all = m.Elements; int v = int.Parse(a[2]);
            for (int k = 1; k <= all.Count; k++) { dynamic e = OutDisp(all, "Item", k); if ((int)e.type == 17) { e.Suppressed = v; Console.WriteLine($"[{e.name}] suprimido={e.Suppressed}"); } }
            return 0; }
        if (step == "massa")
        {   var P = Parts(asm.Mechanism);
            foreach (var n in new[] { "Aranha_Corpo.par:1", "Aranha_Femur.par:1", "Aranha_Tibia.par:1" }) { dynamic p = P[n]; Console.WriteLine($"{n}: antes dens={p.Density} src={p.DensitySource} mat={p.MaterialID} customMass={p.CustomMass}"); }
            dynamic c = P["Aranha_Corpo.par:1"]; dynamic f = P["Aranha_Femur.par:1"];
            try { c.DensitySource = f.DensitySource; } catch (Exception e) { Console.WriteLine("src: " + e.Message); }
            try { c.MaterialID = f.MaterialID; } catch (Exception e) { Console.WriteLine("mat: " + e.Message); }
            try { c.Density = 7.8e-6; } catch (Exception e) { Console.WriteLine("dens: " + e.Message); }
            Console.WriteLine($"corpo depois dens={c.Density} src={c.DensitySource} mat={c.MaterialID}");
            var mp = new double[10]; object o = mp; var args = new object[] { o }; var mod = new System.Reflection.ParameterModifier(1); mod[0] = true;
            try { ((object)c).GetType().InvokeMember("GetAllMassProperties", System.Reflection.BindingFlags.InvokeMethod, null, c, args, new[] { mod }, null, null); Console.WriteLine("massa props: " + string.Join(" ", ((double[])args[0]).Select(v => v.ToString("G4", ci)))); } catch (Exception e) { Console.WriteLine("massprops: " + e.Message); }
            return 0; }
        if (step == "mola")
        {   // fisica mola <tipo> <K> <n1,n2,...|todas> : joelho livre + mola de torcao
            dynamic m = asm.Mechanism; var P = Parts(m); dynamic joints = m.Joints;
            int typ = int.Parse(a[2]); double K = double.Parse(a[3], ci);
            var legs = a[4] == "todas" ? Enumerable.Range(1, 8).ToList() : a[4].Split(',').Select(int.Parse).ToList();
            for (int k = 1; k <= joints.Count; k++)
            {
                dynamic j = OutDisp(joints, "Item", k);
                string I = j.partI.name; if (!I.StartsWith("Aranha_Tibia")) continue;
                int n = int.Parse(I.Substring(I.LastIndexOf(':') + 1)); if (!legs.Contains(n)) continue;
                j.Motions.RotateZ.MotionType = 2;
                dynamic L = j.Location; dynamic O = j.OrientationI;
                dynamic doc = AsmDoc(); dynamic sp = OutDisp(m, "AddSpring", $"Mola joelho {n}", typ, doc.Occurrences.Item((string)j.partI.name), doc.Occurrences.Item((string)j.partJ.name));
                if (sp == null) { Console.WriteLine("AddSpring devolveu null"); return 1; }
                try { sp.Rotational = 1; } catch (Exception e) { Console.WriteLine("Rotational: " + e.Message); }
                try { sp.LocationI.SetPoint((double)L.x, (double)L.y, (double)L.z); sp.LocationJ.SetPoint((double)L.x, (double)L.y, (double)L.z); } catch (Exception e) { Console.WriteLine("Location: " + e.Message); }
                try { sp.Orientation.SetVector((double)O.I, (double)O.J, (double)O.K); } catch (Exception e) { Console.WriteLine("Orient: " + e.Message); }
                try { sp.Stiffness = K; } catch (Exception e) { Console.WriteLine("K: " + e.Message); }
                Console.WriteLine($"[{sp.name}] tipo={sp.type} valid={sp.Valid} rot={sp.Rotational} K={sp.Stiffness} ang={sp.Angle} len={sp.Length} F={sp.force} junta={j.Motions.RotateZ.MotionType} em ({L.x:F1},{L.y:F1},{L.z:F1}) eixo ({O.I:F2},{O.J:F2},{O.K:F2})");
            }
            return 0; }
        if (step == "limpa") { dynamic m = asm.Mechanism; m.DeleteSimulation(0); Console.WriteLine("simulado=" + m.Simulated); return 0; }
        if (step == "molas")
        {   dynamic m = asm.Mechanism; dynamic all = m.Elements;
            for (int k = 1; k <= all.Count; k++) { dynamic e = OutDisp(all, "Item", k); int t = (int)e.type; if (t != 8 && t != 9) continue;
                if (a.Length > 2 && t == 8) e.Stiffness = double.Parse(a[2], ci);
                string info = $"el {k} tipo {t} [{e.name}]";
                foreach (var pn in new[] { "Rotational", "Stiffness", "Angle", "force", "Length", "Valid", "Suppressed" }) { try { info += $" {pn}={((object)e).GetType().InvokeMember(pn, System.Reflection.BindingFlags.GetProperty, null, e, null)}"; } catch { info += $" {pn}=?"; } }
                try { info += $" I={e.partI?.name} J={e.partJ?.name}"; } catch { }
                Console.WriteLine(info); }
            return 0; }
        if (step == "joelhoslivres")
        {   dynamic m = asm.Mechanism; dynamic joints = m.Joints; int n = 0;
            for (int k = 1; k <= joints.Count; k++) { dynamic j = OutDisp(joints, "Item", k); if (((string)j.partI.name).StartsWith("Aranha_Tibia")) { j.Motions.RotateZ.MotionType = 2; n++; } }
            Console.WriteLine("joelhos livres: " + n); return 0; }
        if (step == "abort") { asm.Mechanism.Abort(); Console.WriteLine("abort enviado"); return 0; }
        if (step == "contato")
        {
            dynamic m = asm.Mechanism;
            var P = Parts(m);
            Console.WriteLine($"corpo={P["Aranha_Corpo.par:1"].MotionType} chao={P["Aranha_Chao.par:1"].MotionType}");
            dynamic all = m.Elements; Console.WriteLine("elementos: " + all.Count);
            var cont = new Dictionary<int,int>();
            for (int k = 1; k <= all.Count; k++) { dynamic e = OutDisp(all, "Item", k); int t = (int)e.type; cont[t] = cont.GetValueOrDefault(t) + 1; if (t != 1 && t != 2 && t != 3) Console.WriteLine($"  el {k} tipo {t} [{e.name}]"); }
            Console.WriteLine("  por tipo: " + string.Join(", ", cont.Select(kv => kv.Key + ":" + kv.Value)));
            if (all.Count < 0) return 0;
            for (int k = 1; k <= all.Count; k++)
            {
                dynamic c = OutDisp(all, "Item", k);
                if ((int)c.type != 17) continue;
                Console.WriteLine($" [{c.name}] two={c.TwoPartSets} valid={c.Valid}");
                for (int set = 0; set <= 2; set++) { try { dynamic ps = c.PartSources[set]; Console.WriteLine($"   set {set}: {(ps == null ? "null" : ps.Count.ToString())}"); } catch (Exception e) { Console.WriteLine($"   set {set}: erro {e.Message}"); } }
                if (a.Length > 4 && a[4] == "occ")
                {
                    dynamic doc = AsmDoc();
                    for (int n = 1; n <= 0; n++) { try { c.AddPartSource(1, doc.Occurrences.Item($"Aranha_Tibia.par:{n}")); } catch (Exception e) { Console.WriteLine("  add occ tibia erro " + e.Message); break; } }
                    try { c.AddPartSource(1, doc.Occurrences.Item("Aranha_Chao.par:1")); } catch (Exception e) { Console.WriteLine("  add occ chao erro " + e.Message); }
                    for (int set = 1; set <= 2; set++) { dynamic ps = c.PartSources[set]; Console.WriteLine($"   apos occ set {set}: {ps.Count}"); }
                    Console.WriteLine($"   two={c.TwoPartSets}");
                }
                dynamic cp = c.ContactProperties;
                if (a.Length > 2) { cp.source = int.Parse(a[2]); }
                if (a.Length > 3) { cp.StaticFrictionCoefficient = double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture); cp.DynamicFrictionCoefficient = double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture) * 0.8; cp.StaticFrictionVelocity = 0.01; cp.DynamicFrictionVelocity = 0.1; cp.Stiffness = 1e5; cp.Exponent = 1.5; cp.Damping = 10; cp.Penetration = 0.1; }
                Console.WriteLine($"   src={cp.source} m1={cp.MaterialID1} m2={cp.MaterialID2} k={cp.Stiffness} e={cp.Exponent} c={cp.Damping} pen={cp.Penetration} muS={cp.StaticFrictionCoefficient} muD={cp.DynamicFrictionCoefficient} vS={cp.StaticFrictionVelocity} vD={cp.DynamicFrictionVelocity} rest={cp.CoefficientOfRestitution}/{cp.UseCoefficientOfRestitution}");
            }
            return 0;
        }
        if (step == "sim")
        {
            dynamic m = asm.Mechanism;
            Console.WriteLine("ativo: " + asm.ActiveMechanism);
            try { m.DeleteSimulation(0); } catch { }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            m.Simulate(double.Parse(a[2], ci), int.Parse(a[3]));
            Console.WriteLine($"simulado={m.Simulated} frames={m.Simulation.frames} em {sw.Elapsed.TotalSeconds:F1}s");
            var P = Parts(m);
            dynamic corpo = P["Aranha_Corpo.par:1"];
            int nf = m.Simulation.frames;
            int pid = corpo.id;
            dynamic sim = m.Simulation;
            for (int f = 0; f < 0; f++)
            {
                var v = new double[3];
                for (int comp = 1; comp <= 3; comp++)
                {
                    double val = 0;
                    try { sim.GetCMPosition(comp, f, pid, 0, 0, ref val); } catch (Exception e) { Console.WriteLine("GetCMPosition: " + e.Message); return 1; }
                    v[comp - 1] = val;
                }
                Console.WriteLine($"  quadro {f} t={sim.SimTime[f]:F2}: CM corpo x={v[0]:F2} y={v[1]:F2} z={v[2]:F2}");
            }
            return 0;
        }
        return 1;
    }

    [STAThread]
    static int Main(string[] a)
    {
        if (a.Length > 0 && a[0] == "chao") return Chao();
        if (a.Length > 0 && a[0] == "info") return Info();
        if (a.Length > 0 && a[0] == "fisica") return Fisica(a);
        dynamic addin = Active("Ddmseapi.DDMSEAddin");
        dynamic m = addin.ActiveAssembly.Mechanism;
        dynamic joints = m.Joints;
        int n = joints.Count;
        Console.WriteLine($"juntas {n}");
        string mode = a.Length > 0 ? a[0] : "list";
        if (mode == "frame") { m.Simulation.CurrentFrame = double.Parse(a[1]); Console.WriteLine("quadro " + m.Simulation.CurrentFrame); return 0; }
        if (mode == "init")
        {
            for (int k = 1; k <= n; k++) { dynamic j = OutDisp(joints, "Item", k); dynamic mz = j.Motions.RotateZ;
                Console.WriteLine($"{k} [{j.partI.name}] tipo={mz.MotionType} init={mz.InitialDisplacement} vel={mz.InitialVelocity}"); }
            return 0;
        }
        if (mode == "expr")
        {   // expr <k> <expressao|free> <T> <F>
            dynamic j = OutDisp(joints, "Item", int.Parse(a[1]));
            dynamic mz = j.Motions.RotateZ;
            if (a[2] == "free") mz.MotionType = 2; else { mz.MotionType = 3; mz.Function.SetExpression(a[2]); }
            Console.WriteLine($"{a[1]} [{j.name}] -> {a[2]}");
            try { m.DeleteSimulation(0); } catch { }
            var sw2 = System.Diagnostics.Stopwatch.StartNew();
            m.Simulate(double.Parse(a[3], System.Globalization.CultureInfo.InvariantCulture), int.Parse(a[4]));
            Console.WriteLine($"simulado={m.Simulated} frames={m.Simulation.frames} em {sw2.Elapsed.TotalSeconds:F1}s");
            return 0;
        }
        for (int k = 1; k <= n; k++)
        {
            dynamic j = OutDisp(joints, "Item", k);
            if (j == null) { Console.WriteLine($"{k}: null"); continue; }
            string info = $"{k} [{j.name}] tipo={j.JointType} I=[{j.partI?.name}] J=[{j.partJ?.name}]";
            try { dynamic mz = j.Motions.RotateZ; info += $" rotZ={mz.MotionType}"; } catch (Exception e) { info += " rotZ? " + e.Message; }
            try { dynamic oi = j.OrientationI; dynamic oj = j.OrientationJ; info += $" zI=({oi.I:F2},{oi.J:F2},{oi.K:F2}) zJ=({oj.I:F2},{oj.J:F2},{oj.K:F2})"; } catch (Exception e) { info += " ori? " + e.Message; }
            if (mode == "set") info += " -> " + SetMotion(j, a);
            Console.WriteLine(info);
        }
        if (mode == "set" || mode == "sim")
        {
            double T = double.Parse(a.Length > 1 ? a[1] : "4", System.Globalization.CultureInfo.InvariantCulture);
            int F = int.Parse(a.Length > 2 ? a[2] : "200");
            if (mode == "set") { }
            try { m.DeleteSimulation(0); } catch { }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            m.Simulate(T, F);
            Console.WriteLine($"simulado={m.Simulated} frames={m.Simulation.frames} t={m.Simulation.time} em {sw.Elapsed.TotalSeconds:F1}s");
        }
        return 0;
    }
}
