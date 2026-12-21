#!/bin/bash
# Backtests November 2025 to October 2026, using AEMO's monthly archives (about 6 GB in total).
# Works one month at a time and deletes files once they are used, so it needs about 1.5 GB of free space.
# Safe to stop and start again: finished days are kept in data/results/year.csv.
set -euo pipefail
cd "$(dirname "$0")/../.."

ARCHIVE=https://nemweb.com.au/Reports/Archive
WORK=data/year_work
RESULTS=data/results/year.csv
TOOL=tools/YearBacktest/bin/Release/net10.0/YearBacktest.dll

dotnet build -c Release tools/YearBacktest --nologo -v quiet
mkdir -p $WORK/bids $WORK/dispatch $WORK/public_prices data/results
cp "data/NEM Registration and Exemption List.xlsx" $WORK/

# Downloads a monthly archive and unpacks the daily zips inside it.
fetch() { # folder on NEMWeb, file name, where to unpack
  curl -sSfL --retry 5 --retry-delay 10 -o $WORK/month.zip "$ARCHIVE/$1/$2"
  unzip -qo $WORK/month.zip -d $WORK/$3
  rm $WORK/month.zip
}

for month in 202511 202512 202601 202602 202603 202604 202605 202606 202607 202608 202609 202610; do
  if [ -f $WORK/$month.finished ]; then continue; fi
  echo "== $month $(date +%H:%M)"

  fetch Public_Prices PUBLIC_PRICES_${month}01.zip public_prices
  for zip in $WORK/public_prices/*.zip; do unzip -qo "$zip" -d $WORK/public_prices; rm "$zip"; done
  fetch Next_Day_Dispatch PUBLIC_NEXT_DAY_DISPATCH_${month}01.zip dispatch
  fetch Bidmove_Complete PUBLIC_BIDMOVE_COMPLETE_${month}02.zip bids

  dotnet $TOOL run $WORK $RESULTS

  # Delete the files of every finished day. Days still waiting for a file are kept for next month.
  for day in $(cut -c1-10 $RESULTS | sort -u | tr -d '-'); do
    rm -f $WORK/bids/*_${day}_* $WORK/dispatch/*_${day}_* $WORK/public_prices/*_${day}0000_*
  done
  touch $WORK/$month.finished
done

dotnet $TOOL summary $RESULTS | tee data/results/year_summary.txt
