# Aranha andando: pose cinematica por quadro (PutTransform) + gravador de filme da vista (WMV).
# Uso: powershell -ExecutionPolicy Bypass -File spider-walk-movie.ps1 -Mode record -Frames 144 -Cycles 3 -Out C:\...\x.wmv
# Modos: test (1 pose + dump), reset, codecs, cam, setcam, record, live. Medido no SE 2026 em 2026-11-29.
# Windows PowerShell 5.1 (powershell.exe): o pwsh 7 (.NET moderno) nao tem Marshal.GetActiveObject.
param([string]$Mode="test",[double]$T=0.25,[int]$Frames=96,[double]$Cycles=2,[string]$Out="")
$ErrorActionPreference="Stop"
if($PSVersionTable.PSEdition -ne "Desktop"){throw "rode com powershell.exe (Windows PowerShell 5.1): o pwsh 7 nao tem Marshal.GetActiveObject"}
$app=[Runtime.InteropServices.Marshal]::GetActiveObject("SolidEdge.Application")
$doc=$app.ActiveDocument
if($doc.Name -ne "Aranha.asm"){throw "documento ativo nao e Aranha.asm"}
$occs=$doc.Occurrences
$D=[math]::PI/180
$R=0.017
$base=@(25,60,95,130,-25,-60,-95,-130)   # graus, femures 1..8 (occ 2,4,..,16)
$groupA=@(0,2,5,7)                      # tripe A: E1,E3,D2,D4
$A=12.0; $LiftMax=25.0; $Phi0=60.0
$S=0.022                                  # avanco do corpo por meio ciclo (m)
$script:tib=@(0,0,0,0,0,0,0,0)
function Pose([double]$t){               # t em ciclos
  $c=$t-[math]::Floor($t)
  $bx=$S*2*$t
  $bz=0.0015*[math]::Abs([math]::Sin(2*[math]::PI*$t))
  $occs.Item(1).PutTransform($bx,0.0,$bz,0.0,0.0,0.0)
  for($i=0;$i -lt 8;$i++){
    $ph=$c; if($groupA -notcontains $i){$ph=($c+0.5)%1.0}
    $side= if($base[$i] -gt 0){1.0}else{-1.0}
    if($ph -lt 0.5){ $u=-1+4*$ph; $lift=0.0 }               # apoio: pe vai para tras
    else { $tau=($ph-0.5)*2; $u=1-2*$tau; $lift=$LiftMax*[math]::Sin([math]::PI*$tau) }  # balanco: sobe e volta
    $th=($base[$i]+$side*$A*$u)*$D
    $phi=($Phi0-$lift)*$D
    $px=$bx+$R*[math]::Cos($base[$i]*$D); $py=$R*[math]::Sin($base[$i]*$D); $pz=$bz+0.013
    $occs.Item(2+2*$i).PutTransform($px,$py,$pz,0.0,0.0,$th)
    $kx=$px+0.040*[math]::Cos($th)-0.006*[math]::Sin($th)
    $ky=$py+0.040*[math]::Sin($th)+0.006*[math]::Cos($th)
    $script:tib[$i]=@($kx,$ky,($pz+0.003),$phi,$th)
  }
  for($i=0;$i -lt 8;$i++){ $v=$script:tib[$i]; $occs.Item(3+2*$i).PutTransform($v[0],$v[1],$v[2],0.0,$v[3],$v[4]) }
}
function Dump(){
 for($i=1;$i -le $occs.Count;$i++){ $o=$occs.Item($i)
  $ox=0.0;$oy=0.0;$oz=0.0;$ax=0.0;$ay=0.0;$az=0.0
  $o.GetTransform([ref]$ox,[ref]$oy,[ref]$oz,[ref]$ax,[ref]$ay,[ref]$az)
  "{0} {1:F2} {2:F2} {3:F2} | {4:F1} {5:F1} {6:F1}" -f $i,($ox*1000),($oy*1000),($oz*1000),($ax/$D),($ay/$D),($az/$D) }
}
$view=$app.ActiveWindow.View
if($Mode -eq "test"){ Pose $T; Dump }
elseif($Mode -eq "reset"){ Pose 0.0; $occs.Item(1).PutTransform(0.0,0.0,0.0,0.0,0.0,0.0)
  for($i=0;$i -lt 8;$i++){ $th=$base[$i]*$D; $px=$R*[math]::Cos($th); $py=$R*[math]::Sin($th)
    $occs.Item(2+2*$i).PutTransform($px,$py,0.013,0.0,0.0,$th)
    $occs.Item(3+2*$i).PutTransform($px+0.040*[math]::Cos($th)-0.006*[math]::Sin($th),$py+0.040*[math]::Sin($th)+0.006*[math]::Cos($th),0.016,0.0,60*$D,$th) }
  Dump }
elseif($Mode -eq "codecs"){ try{$view.DestroyMovieRecorder()}catch{"(nada a destruir)"}; $view.CreateMovieRecorder(0); "codec atual: "+$view.MovieCodec+" fps "+$view.MovieFrameRate+" q "+$view.MovieQuality; $view.DestroyMovieRecorder() }
elseif($Mode -eq "record"){
  $view.CreateMovieRecorder(1); $view.MovieCodec="Windows Media Video 9"; $view.MovieQuality=90
  $view.MovieFrameRate=24
  $view.SetMovieResolution(2); $tx=0.066; $view.SetCamera($tx+0.080,-0.212,0.080,$tx,-0.002,-0.005,-0.1176,0.3116,0.9429,$false,5600.0)
  # finally: um gravador deixado criado bloqueia o proximo CreateMovieRecorder
  try{
    $view.BeginMovieRecording($Out)
    $sw=[Diagnostics.Stopwatch]::StartNew()
    for($f=0;$f -lt $Frames;$f++){ Pose ($Cycles*$f/$Frames); $view.Update(); $n=0; $view.AddFrameToMovie($true,[ref]$n) }
  } finally { try{$view.EndMovieRecording()}catch{Write-Verbose "$_"}; try{$view.DestroyMovieRecorder()}catch{Write-Verbose "$_"} }
  "frames: $n  em $($sw.Elapsed.TotalSeconds) s"
}
if($Mode -eq "cam"){ Pose $T; $view.Fit()
 $a1=0.0;$a2=0.0;$a3=0.0;$a4=0.0;$a5=0.0;$a6=0.0;$a7=0.0;$a8=0.0;$a9=0.0; $p=$false; $s=0.0
 $view.GetCamera([ref]$a1,[ref]$a2,[ref]$a3,[ref]$a4,[ref]$a5,[ref]$a6,[ref]$a7,[ref]$a8,[ref]$a9,[ref]$p,[ref]$s)
 "cam: $a1 $a2 $a3 | $a4 $a5 $a6 | $a7 $a8 $a9 persp=$p scale=$s" }
if($Mode -eq "setcam"){ $tx=0.066; $view.SetCamera($tx+0.080,-0.212,0.080,$tx,-0.002,-0.005,-0.1176,0.3116,0.9429,$false,5600.0); Pose $T; $view.Update() }
if($Mode -eq "live"){
  # Anda ao vivo na janela, em laco, ate existir o arquivo de parada; depois volta a pose original.
  $stop=Join-Path $env:TEMP "aranha_parar.txt"; Remove-Item $stop -ErrorAction SilentlyContinue
  $tx=0.066; $view.SetCamera($tx+0.080,-0.212,0.080,$tx,-0.002,-0.005,-0.1176,0.3116,0.9429,$false,5600.0)
  $step=1.0/24; $t=0.0; $n=0
  try{
    while(-not (Test-Path $stop)){
      Pose $t; $view.Update(); $app.DoIdle(); Start-Sleep -Milliseconds 15; $n++
      $t+=$step; if($t -ge $Cycles){ $t=0.0 }
    }
  } finally {
    & $PSCommandPath -Mode reset | Out-Null
    "parou depois de $n quadros"
  }
}
