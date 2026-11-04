using System;
using System.Collections.Generic;
using UnityEngine;

namespace Starforge
{
    [Serializable] public class CraftReq { public string type; public int amount; }

    /// <summary>One BM /datum/crafting_recipe as Tools/import_crafting.py writes it.</summary>
    [Serializable]
    public class BmCraftRecipe
    {
        public string id, name, result, category, subcategory;
        public int amount = 1;
        public CraftReq[] reqs = new CraftReq[0];
        public string[] tools = new string[0];
        public float time;
    }

    [Serializable] class CraftingFile { public BmCraftRecipe[] recipes = new BmCraftRecipe[0]; }

    /// <summary>
    /// The BM crafting menu outside the kitchen (crafting.json): MOD core, weapons, clothing, tools. The recipes become
    /// table recipes with craft = true, so the same check (parts and tools within reach) and the same window serve both.
    /// </summary>
    public static class Crafting
    {
        static FoodRecipe[] recipes;

        public static FoodRecipe[] Recipes
        {
            get
            {
                if (recipes != null) return recipes;
                TextAsset t = Resources.Load<TextAsset>("Data/crafting");
                CraftingFile f = t != null ? JsonUtility.FromJson<CraftingFile>(t.text) : new CraftingFile();
                List<FoodRecipe> l = new List<FoodRecipe>();
                foreach (BmCraftRecipe b in f.recipes)
                {
                    FoodRecipe r = new FoodRecipe { id = b.id, name = b.name, category = b.category, result = b.result, tools = b.tools, time = Mathf.RoundToInt(b.time * 10f), yield = Mathf.Max(1, b.amount), craft = true };
                    r.items = new RecipeItem[b.reqs.Length];
                    for (int i = 0; i < b.reqs.Length; i++) r.items[i] = new RecipeItem { type = b.reqs[i].type, amount = b.reqs[i].amount };
                    l.Add(r);
                }
                recipes = l.ToArray();
                return recipes;
            }
        }

        public static FoodRecipe Get(string id)
        {
            foreach (FoodRecipe r in Recipes) if (r.id == id) return r;
            return null;
        }
    }
}
