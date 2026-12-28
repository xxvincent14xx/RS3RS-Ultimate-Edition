# Sources decompilees : un "return;" nu dans une fonction qui renvoie une valeur est refuse par l'UCC PC.
# En fin de fonction (profondeur 1, juste avant "}") il est retire ; ailleurs il renvoie la valeur par defaut du type.
# Usage : awk -f fix_returns.awk Fichier.uc > Fichier.uc.tmp
function deftype(t) {
	t = tolower(t)
	if (t == "bool") return "false"
	if (t == "int" || t == "float" || t == "byte") return "0"
	if (t == "string") return "\"\""
	if (t == "name") return "''"
	if (t == "vector") return "vect(0,0,0)"
	if (t == "rotator") return "rot(0,0,0)"
	return "none"
}
{
	line = $0
	if (!infn && match(line, /^[ \t]*((simulated|final|static|latent|singular|private|protected|exec|native) +)*(function|event) +[A-Za-z0-9_.<>]+ +[A-Za-z0-9_]+ *\(/)) {
		h = line; sub(/^[ \t]*((simulated|final|static|latent|singular|private|protected|exec|native) +)*(function|event) +/, "", h)
		split(h, parts, /[ (]/); rtype = parts[1]; infn = 1; depth = 0; started = 0; pending = ""
	} else if (!infn && match(line, /^[ \t]*((simulated|final|static|latent|singular|private|protected|exec|native) +)*(function|event) +[A-Za-z0-9_]+ *\(/)) {
		rtype = ""; infn = 1; depth = 0; started = 0; pending = ""
	}
	if (infn) {
		if (pending != "") {
			if (line ~ /^[ \t]*$/) { pending = pending "\n" line; next }
			if (line ~ /^[ \t]*}[ \t]*$/ && depth == 1) { pending = "" }   # retour final : retire
			else { print pending_fix; pending = "" }
		}
		n = split(line, ch, "")
		d0 = depth
		if (rtype != "" && line ~ /^[ \t]*return;[ \t]*$/) {
			if (depth == 1) { pending = line; pending_fix = line; sub(/return;/, "return " deftype(rtype) ";", pending_fix); next }
			sub(/return;/, "return " deftype(rtype) ";", line)
		}
		for (i = 1; i <= n; i++) { if (ch[i] == "{") { depth++; started = 1 } else if (ch[i] == "}") depth-- }
		print line
		if (started && depth == 0) { infn = 0; rtype = "" }
		next
	}
	print line
}
