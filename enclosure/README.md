# Sensor node enclosure

3D-printable box for one DHM sensor node (the `PCB/` board), revision 6.

![Assembly](renders/assembly.png)

| | |
|---|---|
| Outside size | 106.55 × 106.55 × 60.0 mm |
| Board position | On 4 corner pillars, underside 24.1 mm above the floor; lid underside 29.48 mm above the board (measured on a test print) |
| Lid fixing | 2 sliding bolts (tool-free); 4 × M2.5 × 35 mm screws into heat-set inserts optional |
| Buttons | Flexible tabs in the lid, engraved **N** (SW2, GPIO 13, normal) and **D** (SW3, GPIO 12, danger) |
| LEDs | Light guide down to the flush-mounted LEDs, engraved **W N D** |
| Airflow | Honeycomb vents (3 mm cells, 1.2 mm ribs) in both side walls (below and above the board), floor and lid |
| Material | PETG preferred, PLA fine for the prototype; about 135 g per box |

## Folders

| Folder | Contents |
|---|---|
| `print/` | **Print these.** STLs already oriented flat-side-down, plus `PRINT_INSTRUCTIONS.txt` (EARS Creality K1, 0.6 mm nozzle, no supports) |
| `cad/` | SOLIDWORKS 2026 parts and assembly. `DHM_PCB_dummy_check_only` is a stand-in board used for the interference check — not printed |
| `renders/` | Images of the assembly and lid |
| `generator/` | The SOLIDWORKS API script that builds the parts (`run_box.ps1 -Step base6`, `lid6`, `bolt`, `dummy`, `asm6`, `interf`). Dimensions are constants at the top of `DhmBox.cs` |

## What to print

| File | Copies |
|---|---|
| `print/2_Lid_x1_flipped.stl` | 1 — print first and test-fit over the board |
| `print/1_Base_x1.stl` | 1 |
| `print/3_Sliding_Bolt_x2_grip_down.stl` | 2 |

Hardware: 4 × M2.5 brass heat-set inserts (OD 3.5–4 mm, 4 mm long) for the pillar tops.

## Checks done

- SOLIDWORKS interference detection on the full assembly (base, lid, 2 bolts, stand-in board with switches and LEDs): **0 interferences**.
- Heights come from a test-printed lid fitted to the real board (caliper: 33.48 mm from lid top to PCB underside).
- XY positions of holes and buttons come from `PCB/DHM_PCB.kicad_pcb`.

## Still to verify on hardware

- Clearance for the modules hanging under the board (24.1 mm space).
- Button tabs: if a tab doesn't click, add a dot of tape to the post tip; if a switch stays pressed, sand the tip.
- Sliding-bolt detent stiffness with the 0.6 mm nozzle.
