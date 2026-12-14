"""On a new scratch copy, print state before each existing failing assertion. Never used for PASS counts."""
from pathlib import Path
import sys,subprocess as sp,tempfile,os
sys.path.insert(0,str(Path(__file__).resolve().parent/'cases'))
import cases

root=Path(sys.argv[1]).resolve()
with_src=Path(tempfile.mkdtemp(dir=os.environ['TMPDIR'],prefix='map-observe-'))
state={
'Program.cs':{
 'Require(food.CityId == "kornfeld" && food.Day == 4': '03 day={food.Day} target={food.Destination} kmLeft={food.RemainingKm}',
 'Require(swordTrader.CityId': '05 day={swordTrader.Day} target={swordTrader.Destination} kmLeft={swordTrader.RemainingKm} sale={unrequested.Failure}',
 'Require(shortest is not null && shortest.TotalKm == 250': '06 km={shortest?.TotalKm} via={shortest?.Legs[0].B}',
 'Require(forward.PreviewReroute("tiel")?.TotalKm == 50': '07 remaining={forward.PreviewReroute("tiel")?.TotalKm}km',
 'Require(starving.Day == 7': '09 day={starving.Day} debt={starving.HungerDebt} kmLeft={starving.RemainingKm} shownDays={starving.TravelDaysLeft}',
 'Require(merit.Trade("grain", false, 5).Units == 5': '11 day={merit.Day} target={merit.Destination} kmLeft={merit.RemainingKm}',
 'Require(manual.SetManual(true) && manual.TravelDaysLeft == 2': '13 base={manual.TravelDaysLeft} days manualExact={manual.RemainingKm / rules.Travel.BaseKmPerDay / rules.ManualTravel.SpeedMult}',
 'Require(capitalGrain.CityId': '17 day={capitalGrain.Day} target={capitalGrain.Destination} kmLeft={capitalGrain.RemainingKm} sale={capitalSale.Failure}',
 'Require(gaugeSim.Market.FoodGauge': '18 day={gaugeSim.Day} kmLeft={gaugeSim.RemainingKm} gauge={gaugeSim.Market.FoodGauge("lamarche")}',
 'Require(cover23.CityId': '23 day={cover23.Day} coverLeft={cover23.RemainingKm} twinLeft={twin23.RemainingKm} grain={cover23.Quantity("grain")}',
 'Require(seller24.CityId': '24 day={seller24.Day} kmLeft={seller24.RemainingKm} grain={seller24.Quantity("grain")}'},
'AutoRouteTest.cs':{'Check(sim.AutoLaps >= 2 && sim.Animals': '26 day={sim.Day} laps={sim.AutoLaps} horses={animals}->{sim.Animals} wagons={wagons}->{sim.Wagons}'},
'ExpansionTest.cs':{'Check(sim.CityId == "tiel" && sim.Trade(loot': '37 day={sim.Day} target={sim.Destination} left={sim.RemainingKm} loot={sim.Quantity(loot)}'},
'WarTest.cs':{'Check(market.EnemiesOf(Empire).SequenceEqual': '41 empireAllies={string.Join(",",market.AlliesOf(Empire))} enemies={string.Join(",",market.EnemiesOf(Empire))}'}}
for key,data in cases.inputs(root).items():
 dest=with_src/key;dest.parent.mkdir(exist_ok=True,parents=True)
 if dest.parent==with_src/cases.PROJECT.parent and dest.name in {*cases.PINS,'WarTest.cs','AutoRouteTest.cs'}:
  raw=data.decode('utf-8-sig').replace('\r\n','\n');src=raw if dest.name=='AutoRouteTest.cs' else cases.generate(dest.name,raw,dest.name)
  for marker,show in state.get(dest.name,{}).items():
   assert src.count(marker)==1,(marker,src.count(marker))
   src=src.replace(marker,'Console.WriteLine($"OBS '+show+'");\n'+marker)
  data=src.encode('utf8')
 dest.write_bytes(data)
env=cases.environment(with_src)
sp.run([str(cases.DOTNET),'build',str(cases.PROJECT),'-v:q','-p:NuGetAudit=false','--disable-build-servers'],cwd=with_src,env=env,check=True,timeout=180)
for nr in sorted(v[:2] for d in state.values() for v in d.values()):
 env[cases.SELECTOR]=nr
 p=sp.run([str(cases.DOTNET),str(cases.DLL),str(with_src)],cwd=with_src,env=env,stdout=sp.PIPE,stderr=sp.STDOUT,encoding='utf8',timeout=120)
 obs=[s for s in p.stdout.splitlines() if s.startswith('OBS '+nr+' ')]
 assert len(obs)==1 and p.returncode==1,(nr,p.stdout[-400:]);print(*obs)
