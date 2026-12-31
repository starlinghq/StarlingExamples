# Only the numbered retrieval list can establish a source. The answer may span lines.
!answer && $2 == url && $1 ~ /^\[[1-4]\]$/ { refs[$1]=1 }
/^Answer: / { answer=1 }
answer { for (ref in refs) if (index($0, ref)) cited=1 }
END { exit !cited }
